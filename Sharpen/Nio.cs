using System.Linq;
using NetFile = System.IO.File;
using NetDirectory = System.IO.Directory;
using NetPath = System.IO.Path;

namespace Sharpen;

public abstract class Buffer {
	protected internal int position, limit, capacity, mark = -1;
	public int Capacity() => capacity;
	public int Limit() => limit;
	public int Position() => position;
	public int Remaining() => limit - position;
	public bool HasRemaining() => position < limit;
	private protected int Advance(int n) {
		if (n > limit - position) throw new BufferUnderflowException();
		int at = position;
		position += n;
		return at;
	}
}
public class BufferUnderflowException : RuntimeException { }
public class BufferOverflowException : RuntimeException { }
public class InvalidMarkException : System.InvalidOperationException { }
public class ByteBuffer : Buffer, Comparable<ByteBuffer> {
	private readonly byte[] all;
	private readonly int offset;
	private protected ByteBuffer(byte[] all, int offset, int position, int limit, int capacity) => (this.all, this.offset, this.position, this.limit, this.capacity) = (all, offset, position, limit, capacity);
	public static ByteBuffer Allocate(int n) => new(new byte[n], 0, 0, n, n);
	public static ByteBuffer Wrap(byte[] b) => new(b, 0, 0, b.Length, b.Length);
	public static ByteBuffer Wrap(byte[] b, int off, int len) => new(b, 0, off, off + len, b.Length);
	public virtual bool HasArray() => true;
	public virtual byte[] Array() => all;
	public virtual int ArrayOffset() => offset;
	internal System.Span<byte> Left => new(all, offset + position, Remaining());
	public new int Limit() => limit;
	public new int Position() => position;
	public ByteBuffer Position(int n) { position = n; return this; }
	public ByteBuffer Limit(int n) { limit = n; position = System.Math.Min(position, n); return this; }
	public ByteBuffer Flip() { (limit, position, mark) = (position, 0, -1); return this; }
	public ByteBuffer Clear() { (limit, position, mark) = (capacity, 0, -1); return this; }
	public ByteBuffer Rewind() { (position, mark) = (0, -1); return this; }
	public ByteBuffer Mark() { mark = position; return this; }
	public ByteBuffer Reset() { position = mark < 0 ? throw new InvalidMarkException() : mark; return this; }
	public ByteBuffer Slice() => new(all, offset + position, 0, Remaining(), Remaining());
	public byte Get() => all[offset + Advance(1)];
	public byte Get(int i) => all[offset + i];
	public ByteBuffer Get(byte[] b) => Get(b, 0, b.Length);
	public ByteBuffer Get(byte[] b, int off, int len) { System.Array.Copy(all, offset + Advance(len), b, off, len); return this; }
	public int GetInt() => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(new System.ReadOnlySpan<byte>(all, offset + Advance(4), 4));
	public ByteBuffer Put(byte b) { all[offset + Advance(1)] = b; return this; }
	public ByteBuffer Put(byte[] b) => Put(b, 0, b.Length);
	public ByteBuffer Put(byte[] b, int off, int len) { System.Array.Copy(b, off, all, offset + Advance(len), len); return this; }
	public ByteBuffer PutInt(int i) { System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(new System.Span<byte>(all, offset + Advance(4), 4), i); return this; }
	public ByteBuffer PutLong(long l) { System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(new System.Span<byte>(all, offset + Advance(8), 8), l); return this; }
	public int CompareTo(ByteBuffer o) => System.MemoryExtensions.SequenceCompareTo<byte>(Left, o.Left);
	public override bool Equals(object o) => o is ByteBuffer b && System.MemoryExtensions.SequenceEqual<byte>(Left, b.Left);
	public override int GetHashCode() {
		int hash = 1;
		foreach (byte b in Left) hash = 31 * hash + b;
		return hash;
	}
}
public class MappedByteBuffer : ByteBuffer { internal MappedByteBuffer(byte[] all) : base(all, 0, 0, all.Length, all.Length) { } }
public class CharBuffer : Buffer, CharSequence {
	internal readonly char[] all;
	private CharBuffer(char[] all) => (this.all, limit, capacity) = (all, all.Length, all.Length);
	public static CharBuffer Wrap(CharSequence s) => new(s.ToString().ToCharArray());
	public static CharBuffer Wrap(char[] c) => new(c);
	public static CharBuffer Wrap(char[] c, int off, int len) => new(c) { position = off, limit = off + len };
	public new int Limit() => limit;
	public new int Position() => position;
	public CharBuffer Limit(int n) { limit = n; return this; }
	public CharBuffer Position(int n) { position = n; return this; }
	public char[] Array() => all;
	public char Get() => all[Advance(1)];
	public int Length() => Remaining();
	public char CharAt(int i) => all[position + i];
	public CharSequence SubSequence(int from, int to) => Strings.Chars(ToString()[from..to]);
	public override string ToString() => new(all, position, Remaining());
}

public class CharacterCodingException : System.IO.IOException { }
public class IllegalCharsetNameException(string name) : System.ArgumentException(name) { }
public class UnsupportedCharsetException(string name) : System.ArgumentException(name) { }
public sealed class CodingErrorAction { public static readonly CodingErrorAction REPORT = new(), REPLACE = new(), IGNORE = new(); }
public sealed class Charset(System.Text.Encoding encoding, string name) : Comparable<Charset> {
	internal readonly System.Text.Encoding encoding = encoding;
	static Charset() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
	public static Charset DefaultCharset() => StandardCharsets.UTF_8;
	public static Charset ForName(string name) {
		if (string.IsNullOrEmpty(name) || !name.All(c => char.IsAsciiLetterOrDigit(c) || "-+.:_".Contains(c))) throw new IllegalCharsetNameException(name);
		switch (name.ToUpperInvariant()) {
			case "UTF-8" or "UTF8": return StandardCharsets.UTF_8;
			case "US-ASCII" or "ASCII": return StandardCharsets.US_ASCII;
			case "ISO-8859-1" or "LATIN1" or "ISO8859_1" or "8859_1": return StandardCharsets.ISO_8859_1;
			case "UTF-16": return new(new System.Text.UnicodeEncoding(true, false), "UTF-16");
		}
		try {
			System.Text.Encoding e = System.Text.Encoding.GetEncoding(name.Replace('_', '-'));
			return new(e, e.WebName.ToUpperInvariant());
		} catch (System.ArgumentException) {
			throw new UnsupportedCharsetException(name);
		}
	}
	public string Name() => name;
	public CharBuffer Decode(ByteBuffer b) {
		char[] c = new char[encoding.GetCharCount(b.Left)];
		encoding.GetChars(b.Left, c);
		b.Position(b.Limit());
		return CharBuffer.Wrap(c);
	}
	public ByteBuffer Encode(CharBuffer c) => ByteBuffer.Wrap(encoding.GetBytes(c.ToString()));
	public ByteBuffer Encode(string s) => ByteBuffer.Wrap(encoding.GetBytes(s));
	public CharsetDecoder NewDecoder() => new(this);
	public CharsetEncoder NewEncoder() => new(this);
	public int CompareTo(Charset o) => string.CompareOrdinal(name, o.Name());
	public override bool Equals(object o) => o is Charset c && c.Name() == name;
	public override int GetHashCode() => name.GetHashCode();
	public override string ToString() => name;
}
public static class StandardCharsets {
	public static readonly Charset UTF_8 = new(new System.Text.UTF8Encoding(false), "UTF-8"), US_ASCII = new(System.Text.Encoding.ASCII, "US-ASCII"), ISO_8859_1 = new(System.Text.Encoding.Latin1, "ISO-8859-1");
}
public sealed class CharsetDecoder(Charset cs) {
	private bool report = true;
	public CharsetDecoder OnMalformedInput(CodingErrorAction a) { report = a == CodingErrorAction.REPORT; return this; }
	public CharsetDecoder OnUnmappableCharacter(CodingErrorAction a) => this;
	public CharBuffer Decode(ByteBuffer b) {
		if (!report) return cs.Decode(b);
		try {
			System.Text.Encoding strict = (System.Text.Encoding)cs.encoding.Clone();
			strict.DecoderFallback = System.Text.DecoderFallback.ExceptionFallback;
			return new Charset(strict, "").Decode(b);
		} catch (System.Text.DecoderFallbackException) {
			throw new CharacterCodingException();
		}
	}
}
public sealed class CoderResult {
	internal static readonly CoderResult UNDERFLOW = new(), OVERFLOW = new(), BAD = new();
	public bool IsUnderflow() => this == UNDERFLOW;
	public bool IsOverflow() => this == OVERFLOW;
	public void ThrowException() => throw (this == BAD ? new CharacterCodingException() : new BufferUnderflowException());
}
public sealed class CharsetEncoder {
	private readonly System.Text.Encoding strict;
	internal CharsetEncoder(Charset cs) {
		strict = (System.Text.Encoding)cs.encoding.Clone();
		strict.EncoderFallback = System.Text.EncoderFallback.ExceptionFallback;
	}
	public CharsetEncoder OnMalformedInput(CodingErrorAction a) => this;
	public CharsetEncoder OnUnmappableCharacter(CodingErrorAction a) => this;
	public CharsetEncoder Reset() => this;
	public bool CanEncode(CharSequence s) {
		try {
			strict.GetByteCount(s.ToString());
			return true;
		} catch (System.Text.EncoderFallbackException) {
			return false;
		}
	}
	public ByteBuffer Encode(CharBuffer c) {
		try {
			return ByteBuffer.Wrap(strict.GetBytes(c.ToString()));
		} catch (System.Text.EncoderFallbackException) {
			throw new CharacterCodingException();
		}
	}
	/// <summary>Takes as many characters as there is room for.</summary>
	public CoderResult Encode(CharBuffer c, ByteBuffer into, bool end) {
		while (c.HasRemaining()) {
			int n = char.IsHighSurrogate(c.CharAt(0)) && c.Remaining() > 1 && char.IsLowSurrogate(c.CharAt(1)) ? 2 : 1;
			byte[] b;
			try {
				b = strict.GetBytes(c.all, c.Position(), n);
			} catch (System.Text.EncoderFallbackException) {
				return CoderResult.BAD;
			}
			if (b.Length > into.Remaining()) return CoderResult.OVERFLOW;
			into.Put(b);
			c.Position(c.Position() + n);
		}
		return CoderResult.UNDERFLOW;
	}
}

public interface Channel : Closeable { bool IsOpen(); }
public interface ReadableByteChannel : Channel { int Read(ByteBuffer into); }
public interface WritableByteChannel : Channel { int Write(ByteBuffer from); }
public static class Channels {
	private sealed class In(ReadableByteChannel c) : InputStream {
		public override int Read() {
			byte[] one = new byte[1];
			return Read(one, 0, 1) < 1 ? -1 : one[0];
		}
		public override int Read(byte[] b, int off, int len) => len == 0 ? 0 : c.Read(ByteBuffer.Wrap(b, off, len));
		public override void Close() => c.Close();
	}
	private sealed class Out(WritableByteChannel c) : OutputStream {
		public override void Write(int b) => Write(new[] { (byte)b }, 0, 1);
		public override void Write(byte[] b, int off, int len) {
			for (ByteBuffer all = ByteBuffer.Wrap(b, off, len); all.HasRemaining(); ) c.Write(all);
		}
		public override void Close() => c.Close();
	}
	public static InputStream NewInputStream(ReadableByteChannel c) => new In(c);
	public static OutputStream NewOutputStream(WritableByteChannel c) => new Out(c);
}
public class OverlappingFileLockException : System.InvalidOperationException { }
public class FileLock(System.IO.FileStream of) : AutoCloseable {
	private bool valid = true;
	public virtual bool IsValid() => valid;
	public virtual void Release() {
		if (valid && !System.OperatingSystem.IsMacOS() && !System.OperatingSystem.IsIOS()) of.Unlock(0, long.MaxValue);
		valid = false;
	}
	public virtual void Close() => Release();
}
public class FileChannel(System.IO.FileStream of) : ReadableByteChannel, WritableByteChannel {
	public sealed class MapMode { public static readonly MapMode READ_ONLY = new(), READ_WRITE = new(); }
	private bool open = true;
	public static FileChannel Open(Path p, params OpenOption[] options) => new(Files.Open(p, options));
	public virtual bool IsOpen() => open;
	public virtual void Close() {
		open = false;
		of.Dispose();
	}
	public virtual void Force(bool all) => of.Flush(true);
	public virtual long Size() => of.Length;
	public virtual long Position() => of.Position;
	public virtual FileChannel Position(long at) { of.Position = at; return this; }
	public virtual MappedByteBuffer Map(MapMode mode, long at, long size) {
		byte[] b = new byte[(int)size];
		System.IO.RandomAccess.Read(of.SafeFileHandle, b, at);
		return new(b);
	}
	public virtual int Read(ByteBuffer into) {
		int n = of.Read(into.Left);
		into.Position(into.Position() + n);
		return n == 0 ? -1 : n;
	}
	public virtual int Write(ByteBuffer from) {
		int n = from.Remaining();
		of.Write(from.Left);
		from.Position(from.Limit());
		return n;
	}
	public virtual long TransferFrom(ReadableByteChannel from, long at, long count) {
		long before = of.Position, all = 0;
		of.Position = at;
		ByteBuffer b = ByteBuffer.Allocate(65536);
		while (all < count) {
			b.Clear().Limit((int)System.Math.Min(b.Capacity(), count - all));
			int n = from.Read(b);
			if (n <= 0) break;
			Write(b.Flip());
			all += n;
		}
		of.Position = before;
		return all;
	}
	public virtual FileLock TryLock() {
		if (System.OperatingSystem.IsMacOS() || System.OperatingSystem.IsIOS()) return new(of);
		try {
			of.Lock(0, long.MaxValue);
			return new(of);
		} catch (System.IO.IOException) {
			return null;
		}
	}
}

public class InvalidPathException(string input, string reason) : System.ArgumentException(reason + ": " + input) { }
public class DirectoryIteratorException(System.IO.IOException cause) : ConcurrentModificationException { public virtual System.Exception GetCause() => cause; }
public class FileSystemException : System.IO.IOException {
	public FileSystemException(string file) : base(file) { }
	public FileSystemException(string file, string other, string reason) : base(file + (other == null ? "" : " -> " + other) + (reason == null ? "" : ": " + reason)) { }
}
public class AccessDeniedException(string file) : FileSystemException(file) { }
public class AtomicMoveNotSupportedException(string file) : FileSystemException(file) { }
public class DirectoryNotEmptyException(string file) : FileSystemException(file) { }
public class FileAlreadyExistsException(string file) : FileSystemException(file) { }
public class NoSuchFileException(string file) : FileSystemException(file) { }
public class NotDirectoryException(string file) : FileSystemException(file) { }
public class FileSystemLoopException(string file) : FileSystemException(file) { }
public class NotLinkException(string file) : FileSystemException(file) { }

public interface OpenOption { }
public interface CopyOption { }
public sealed class LinkOption : Enum, OpenOption, CopyOption { public static readonly LinkOption NOFOLLOW_LINKS = Make("NOFOLLOW_LINKS", 0); private static LinkOption Make(string name, int at) => (LinkOption)new LinkOption().Init(name, at); }
public sealed class StandardCopyOption : Enum, CopyOption { public static readonly StandardCopyOption ATOMIC_MOVE = Make("ATOMIC_MOVE", 0), REPLACE_EXISTING = Make("REPLACE_EXISTING", 1), COPY_ATTRIBUTES = Make("COPY_ATTRIBUTES", 2); private static StandardCopyOption Make(string name, int at) => (StandardCopyOption)new StandardCopyOption().Init(name, at); }
public sealed class StandardOpenOption : Enum, OpenOption { public static readonly StandardOpenOption READ = Make("READ", 0), WRITE = Make("WRITE", 1), APPEND = Make("APPEND", 2), CREATE = Make("CREATE", 3), CREATE_NEW = Make("CREATE_NEW", 4), TRUNCATE_EXISTING = Make("TRUNCATE_EXISTING", 5), SYNC = Make("SYNC", 6), DSYNC = Make("DSYNC", 7), SPARSE = Make("SPARSE", 8), DELETE_ON_CLOSE = Make("DELETE_ON_CLOSE", 9); private static StandardOpenOption Make(string name, int at) => (StandardOpenOption)new StandardOpenOption().Init(name, at); }
public class FileVisitOption : Enum { }
public sealed class FileVisitResult : Enum { public static readonly FileVisitResult CONTINUE = Make("CONTINUE", 0), TERMINATE = Make("TERMINATE", 1), SKIP_SUBTREE = Make("SKIP_SUBTREE", 2); private static FileVisitResult Make(string name, int at) => (FileVisitResult)new FileVisitResult().Init(name, at); }
public interface FileVisitor<in T> { FileVisitResult PreVisitDirectory(T t, BasicFileAttributes a); FileVisitResult VisitFile(T t, BasicFileAttributes a); FileVisitResult VisitFileFailed(T t, System.IO.IOException e); FileVisitResult PostVisitDirectory(T t, System.IO.IOException e); }
public class SimpleFileVisitor<T> : FileVisitor<T> {
	public virtual FileVisitResult PreVisitDirectory(T t, BasicFileAttributes a) => FileVisitResult.CONTINUE;
	public virtual FileVisitResult VisitFile(T t, BasicFileAttributes a) => FileVisitResult.CONTINUE;
	public virtual FileVisitResult VisitFileFailed(T t, System.IO.IOException e) => throw e;
	public virtual FileVisitResult PostVisitDirectory(T t, System.IO.IOException e) => e != null ? throw e : FileVisitResult.CONTINUE;
}

public sealed class FileTime : Comparable<FileTime> {
	private readonly Instant at;
	private FileTime(Instant at) => this.at = at;
	public static FileTime From(Instant at) => new(at);
	public static FileTime From(long time, TimeUnit unit) => FromMillis(unit.ToMillis(time));
	public long To(TimeUnit unit) => unit.Convert(ToMillis(), TimeUnit.MILLISECONDS);
	public static FileTime FromMillis(long millis) => new(Instant.OfEpochMilli(millis));
	internal static FileTime Of(System.DateTime t) => new(Instant.Of(t));
	public Instant ToInstant() => at;
	public long ToMillis() => at.ToEpochMilli();
	public int CompareTo(FileTime o) => at.CompareTo(o.at);
	public override bool Equals(object o) => o is FileTime t && at.Equals(t.at);
	public override int GetHashCode() => at.GetHashCode();
	public override string ToString() => at.ToString();
}
public class PosixFilePermission : Enum {
	internal readonly System.IO.UnixFileMode bit;
	private PosixFilePermission(int bit) => this.bit = (System.IO.UnixFileMode)bit;
	private static PosixFilePermission Make(int bit, string name, int ordinal) => (PosixFilePermission)new PosixFilePermission(bit).Init(name, ordinal);
	public static readonly PosixFilePermission OWNER_READ = Make(256, "OWNER_READ", 0), OWNER_WRITE = Make(128, "OWNER_WRITE", 1), OWNER_EXECUTE = Make(64, "OWNER_EXECUTE", 2), GROUP_READ = Make(32, "GROUP_READ", 3), GROUP_WRITE = Make(16, "GROUP_WRITE", 4),
		GROUP_EXECUTE = Make(8, "GROUP_EXECUTE", 5), OTHERS_READ = Make(4, "OTHERS_READ", 6), OTHERS_WRITE = Make(2, "OTHERS_WRITE", 7), OTHERS_EXECUTE = Make(1, "OTHERS_EXECUTE", 8);
}
public interface FileAttribute<T> { }
public interface FileAttributeView { }
public interface BasicFileAttributes {
	FileTime CreationTime(); FileTime LastModifiedTime(); FileTime LastAccessTime(); bool IsDirectory(); bool IsRegularFile(); bool IsSymbolicLink(); long Size(); object FileKey();
}
public interface PosixFileAttributes : BasicFileAttributes { Set<PosixFilePermission> Permissions(); }
public interface BasicFileAttributeView : FileAttributeView { BasicFileAttributes ReadAttributes(); }
public interface PosixFileAttributeView : BasicFileAttributeView { new PosixFileAttributes ReadAttributes(); }
/// <summary>Read once. There is no key of the file: JGit compares the time and the size then.</summary>
internal sealed class ReadOnce : PosixFileAttributes {
	private readonly System.IO.FileSystemInfo info;
	private readonly bool link, directory;
	private readonly long size;
	internal ReadOnce(string path, bool follow) {
		info = File.Info(path) ?? throw new NoSuchFileException(path);
		if (follow && info.LinkTarget != null) info = Guard.Try(() => info.ResolveLinkTarget(true)) is { Exists: true } target ? target : throw new NoSuchFileException(path);
		link = info.LinkTarget != null;
		directory = !link && (info.Attributes & System.IO.FileAttributes.Directory) != 0;
		size = link ? System.Text.Encoding.UTF8.GetByteCount(info.LinkTarget) : info is System.IO.FileInfo f ? f.Length : 0;
		_ = info.LastWriteTimeUtc;
		key = Key(info.FullName);
	}
	public FileTime CreationTime() => FileTime.Of(info.CreationTimeUtc);
	public FileTime LastModifiedTime() => FileTime.Of(info.LastWriteTimeUtc);
	public FileTime LastAccessTime() => FileTime.Of(info.LastAccessTimeUtc);
	public bool IsDirectory() => directory;
	public bool IsRegularFile() => !link && !directory;
	public bool IsSymbolicLink() => link;
	public long Size() => size;
	private readonly string key;
	public object FileKey() => key;
	/// <summary>The number that a file keeps when it gets another name. .NET does not tell it; the structure starts with it on all systems for which this is asked.</summary>
	private static unsafe string Key(string path) {
		bool apple = System.OperatingSystem.IsMacOS() || System.OperatingSystem.IsIOS();
		if (!apple && !System.OperatingSystem.IsLinux() && !System.OperatingSystem.IsAndroid() || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture is not System.Runtime.InteropServices.Architecture.Arm64 && apple) return null;
		ulong* all = stackalloc ulong[64];
		try {
			return Stat(path, all) != 0 ? null : "(dev=" + (apple ? all[0] & uint.MaxValue : all[0]) + ",ino=" + all[1] + ")";
		} catch (System.Exception e) when (e is System.EntryPointNotFoundException or System.DllNotFoundException) {
			return null;
		}
	}
	[System.Runtime.InteropServices.DllImport("libc", EntryPoint = "stat")]
	private static extern unsafe int Stat([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, ulong* into);
	public Set<PosixFilePermission> Permissions() => Files.Permissions(info.UnixFileMode);
}
internal sealed class AttributeView(Path p, bool follow) : PosixFileAttributeView {
	public PosixFileAttributes ReadAttributes() => new ReadOnce(p.ToString(), follow);
	BasicFileAttributes BasicFileAttributeView.ReadAttributes() => ReadAttributes();
}
public static class PosixFilePermissions {
	private static readonly PosixFilePermission[] all = [PosixFilePermission.OWNER_READ, PosixFilePermission.OWNER_WRITE, PosixFilePermission.OWNER_EXECUTE, PosixFilePermission.GROUP_READ, PosixFilePermission.GROUP_WRITE, PosixFilePermission.GROUP_EXECUTE, PosixFilePermission.OTHERS_READ, PosixFilePermission.OTHERS_WRITE, PosixFilePermission.OTHERS_EXECUTE];
	public static string ToString(Set<PosixFilePermission> p) => string.Concat(all.Select((one, i) => p.Contains(one) ? "rwx"[i % 3] : '-'));
	public static Set<PosixFilePermission> FromString(string s) {
		HashSet<PosixFilePermission> set = new();
		for (int i = 0; i < 9; i++) if (s[i] != '-') set.Add(all[i]);
		return set;
	}
}
public class FileSystemProvider {
	public virtual void CheckAccess(Path p, params AccessMode[] modes) {
		if (!Files.Exists(p)) throw new NoSuchFileException(p.ToString());
	}
	public virtual V GetFileAttributeView<V>(Path p, System.Type type, params LinkOption[] options) => type == typeof(PosixFileAttributeView) && System.OperatingSystem.IsWindows() ? default : (V)(object)new AttributeView(p, options.Length == 0);
}
public class FileSystem {
	private static readonly FileSystemProvider provider = new();
	public virtual FileSystemProvider Provider() => provider;
	public virtual string GetSeparator() => File.separator;
	public virtual Path GetPath(string first, params string[] more) => Paths.Get(first, more);
	public virtual Set<string> SupportedFileAttributeViews() => System.OperatingSystem.IsWindows() ? Set.Of("basic") : Set.Of("basic", "posix");
	/// <summary>The system's own file system is never closed.</summary>
	public virtual void Close() => throw new System.NotSupportedException();
	public virtual bool IsOpen() => true;
}
public static class FileSystems {
	private static readonly FileSystem system = Paths.Get(".").GetFileSystem();
	public static FileSystem GetDefault() => system;
}
public class FileStore(string path) {
	private readonly string root = Root(path);
	private static string Root(string path) {
		string full = NetPath.GetFullPath(path), best = NetPath.GetPathRoot(full);
		try {
			foreach (System.IO.DriveInfo d in System.IO.DriveInfo.GetDrives()) if (full.StartsWith(d.Name, System.StringComparison.Ordinal) && d.Name.Length > best.Length) best = d.Name;
		} catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException or System.PlatformNotSupportedException) { }
		return best;
	}
	private System.IO.DriveInfo Drive => new(root);
	public virtual long GetTotalSpace() => Drive.TotalSize;
	public virtual long GetUnallocatedSpace() => Drive.TotalFreeSpace;
	public virtual long GetUsableSpace() => Drive.AvailableFreeSpace;
	public virtual string Name() => root;
	public virtual object GetAttribute(string name) => throw new System.NotSupportedException(name);
	public override bool Equals(object o) => o is FileStore f && f.root == root;
	public override int GetHashCode() => root.GetHashCode();
	public override string ToString() => root;
}

public class Path : Comparable<Path>, Iterable<Path> {
	private static readonly FileSystem system = new();
	private readonly string path;
	internal Path(string path) => this.path = path.Contains('\0') ? throw new InvalidPathException(path, "Nul character not allowed") : new File(path).GetPath();
	private string Root => NetPath.GetPathRoot(path) ?? "";
	private string[] Names => path[Root.Length..].Split(NetPath.DirectorySeparatorChar, System.StringSplitOptions.RemoveEmptyEntries);
	public static Path Of(string s) => new(s);
	public virtual FileSystem GetFileSystem() => system;
	public virtual bool IsAbsolute() => NetPath.IsPathFullyQualified(path);
	public virtual Path GetFileName() => Names is { Length: > 0 } n ? Of(n[^1]) : path.Length == 0 ? this : null;
	public virtual Path GetName(int i) => Of(Names[i]);
	public virtual int GetNameCount() => path.Length == 0 ? 1 : Names.Length;
	public virtual Path GetParent() => new File(path).GetParent() is { } p ? Of(p) : null;
	public virtual Path GetRoot() => Root.Length == 0 ? null : Of(Root);
	public virtual Path Normalize() {
		System.Collections.Generic.List<string> all = new();
		foreach (string n in Names) {
			if (n == ".") continue;
			if (n == ".." && all.Count > 0 && all[^1] != "..") all.RemoveAt(all.Count - 1);
			else if (n != ".." || Root.Length == 0) all.Add(n);
		}
		return Of(Root + string.Join(NetPath.DirectorySeparatorChar, all));
	}
	public virtual Path Relativize(Path other) {
		string[] a = Names, b = other.Names;
		int same = 0;
		while (same < a.Length && same < b.Length && string.Equals(a[same], b[same], System.OperatingSystem.IsWindows() ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal)) same++;
		return Of(string.Join(NetPath.DirectorySeparatorChar, Enumerable.Repeat("..", a.Length - same).Concat(b.Skip(same))));
	}
	public virtual Path Resolve(string other) => Resolve(Of(other));
	public virtual Path Resolve(Path other) => other.IsAbsolute() ? other : other.path.Length == 0 ? this : path.Length == 0 ? other : Of(path + NetPath.DirectorySeparatorChar + other.path);
	public virtual Path ResolveSibling(string other) => GetParent() is { } p ? p.Resolve(other) : Of(other);
	public virtual bool StartsWith(Path other) => other.Root == Root && other.Names.Length <= Names.Length && Names.Take(other.Names.Length).SequenceEqual(other.Names);
	public virtual Path Subpath(int from, int to) => Of(string.Join(NetPath.DirectorySeparatorChar, Names[from..to]));
	public virtual Path ToAbsolutePath() => Of(new File(path).GetAbsolutePath());
	public virtual Path ToRealPath(params LinkOption[] options) => Of(Files.Real(NetPath.GetFullPath(ToAbsolutePath().path), true));
	public virtual File ToFile() => new(path);
	public virtual URI ToUri() => ToFile().ToURI();
	public virtual Iterator<Path> Iterator() => new EnumeratorIterator<Path>(Names.Select(Of));
	public virtual int CompareTo(Path o) => string.CompareOrdinal(path, o.path);
	public override bool Equals(object o) => o is Path p && new File(path).Equals(new File(p.path));
	public override int GetHashCode() => new File(path).GetHashCode();
	public override string ToString() => path;
}
public static class Paths { public static Path Get(URI at) => new File(at).ToPath(); public static Path Get(string first, params string[] more) => new(string.Join(NetPath.DirectorySeparatorChar, more.Prepend(first).Where(s => s.Length > 0))); }

public class DirectoryStream<T>(System.Collections.Generic.IEnumerable<T> all) : Iterable<T>, Closeable {
	public virtual Iterator<T> Iterator() => new EnumeratorIterator<T>(all);
	public virtual void Close() { }
}
public static class DirectoryStream {
	public interface Filter<in T> { bool Accept(T t); }
	public sealed class FilterLambda<T>(System.Func<T, bool> body) : Filter<T> { public bool Accept(T t) => body(t); }
}

public enum AccessMode { READ, WRITE, EXECUTE }
public static class Files {
	public static BufferedWriter NewBufferedWriter(Path p, Charset cs, params OpenOption[] options) => new(new OutputStreamWriter(NewOutputStream(p, options), cs));
	public static List<string> ReadAllLines(Path p, Charset cs) => Arrays.AsList(Try(p, s => System.IO.File.ReadAllLines(s, cs.encoding)));
	public static V GetFileAttributeView<V>(Path p, System.Type type, params LinkOption[] options) => type == typeof(AclFileAttributeView) ? default : p.GetFileSystem().Provider().GetFileAttributeView<V>(p, type, options);
	/// <summary>.NET does not tell who owns a file.</summary>
	public static UserPrincipal GetOwner(Path p, params LinkOption[] options) => throw new System.NotSupportedException("owner");
	private static readonly bool windows = System.OperatingSystem.IsWindows();
	/// <summary>Calls the file system and throws what Java throws.</summary>
	private static T Try<T>(Path p, System.Func<string, T> body) {
		string s = p.ToString();
		try {
			return body(s);
		} catch (System.Exception e) when (e is System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException) {
			throw new NoSuchFileException(s);
		} catch (System.UnauthorizedAccessException) {
			throw new AccessDeniedException(s);
		}
	}
	private static void Do(Path p, System.Action<string> body) => Try(p, s => { body(s); return 0; });
	public static Path CreateTempDirectory(string prefix) => new File(System.IO.Directory.CreateTempSubdirectory(prefix).FullName).ToPath();
	public static Path CreateTempFile(Path folder, string prefix, string suffix) => File.CreateTempFile(prefix, suffix, folder.ToFile()).ToPath();
	private static System.IO.FileSystemInfo Need(string s) => File.Info(s) ?? throw new NoSuchFileException(s);
	internal static string Real(string full, bool must) {
		string root = NetPath.GetPathRoot(full), at = root;
		string[] names = full[root.Length..].Split(NetPath.DirectorySeparatorChar, System.StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0, links = 0; i < names.Length; i++) {
			string next = NetPath.Combine(at, names[i]);
			System.IO.FileSystemInfo info = File.Info(next);
			if (info == null) {
				if (must) throw new NoSuchFileException(full);
				return NetPath.Combine(new[] { at }.Concat(names[i..]).ToArray());
			}
			if (info.LinkTarget is { } target) {
				if (++links > 40) throw new System.IO.IOException("Too many levels of symbolic links: " + full);
				full = NetPath.GetFullPath(NetPath.Combine(new[] { NetPath.GetFullPath(NetPath.Combine(at, target)) }.Concat(names[(i + 1)..]).ToArray()));
				(root, at) = (NetPath.GetPathRoot(full), NetPath.GetPathRoot(full));
				names = full[root.Length..].Split(NetPath.DirectorySeparatorChar, System.StringSplitOptions.RemoveEmptyEntries);
				i = -1;
				continue;
			}
			at = next;
		}
		return at;
	}
	internal static Set<PosixFilePermission> Permissions(System.IO.UnixFileMode mode) {
		EnumSet<PosixFilePermission> all = EnumSet.NoneOf<PosixFilePermission>(null);
		foreach (PosixFilePermission p in EnumSet.AllOf<PosixFilePermission>(typeof(PosixFilePermission))) if ((mode & p.bit) != 0) all.Add(p);
		return all;
	}
	internal static System.IO.FileStream Open(Path p, OpenOption[] options) {
		bool Has(StandardOpenOption o) => options.Contains(o);
		bool write = Has(StandardOpenOption.WRITE) || Has(StandardOpenOption.APPEND) || Has(StandardOpenOption.CREATE) || Has(StandardOpenOption.CREATE_NEW);
		System.IO.FileMode mode = Has(StandardOpenOption.CREATE_NEW) ? System.IO.FileMode.CreateNew : Has(StandardOpenOption.APPEND) ? System.IO.FileMode.Append : Has(StandardOpenOption.TRUNCATE_EXISTING) ? System.IO.FileMode.Create : Has(StandardOpenOption.CREATE) ? System.IO.FileMode.OpenOrCreate : System.IO.FileMode.Open;
		return Try(p, s => new System.IO.FileStream(s, mode, !write ? System.IO.FileAccess.Read : Has(StandardOpenOption.READ) ? System.IO.FileAccess.ReadWrite : System.IO.FileAccess.Write, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete, 1, Has(StandardOpenOption.SYNC) ? System.IO.FileOptions.WriteThrough : 0));
	}

	public static bool Exists(Path p, params LinkOption[] o) => o.Length == 0 ? File.Exists(p.ToString()) : File.Info(p.ToString()) != null;
	public static bool IsDirectory(Path p, params LinkOption[] o) => NetDirectory.Exists(p.ToString()) && (o.Length == 0 || !IsSymbolicLink(p));
	public static bool IsRegularFile(Path p, params LinkOption[] o) => NetFile.Exists(p.ToString()) && (o.Length == 0 ? File.Exists(p.ToString()) : !IsSymbolicLink(p));
	public static bool IsSymbolicLink(Path p) => File.Info(p.ToString())?.LinkTarget != null;
	public static bool IsExecutable(Path p) => p.ToFile().CanExecute();
	public static bool IsWritable(Path p) => p.ToFile().CanWrite();
	public static bool IsHidden(Path p) => p.ToFile().IsHidden();
	public static long Size(Path p) => ReadAttributes<BasicFileAttributes>(p, typeof(BasicFileAttributes)).Size();
	public static FileTime GetLastModifiedTime(Path p, params LinkOption[] o) => ReadAttributes<BasicFileAttributes>(p, typeof(BasicFileAttributes), o).LastModifiedTime();
	public static Path SetLastModifiedTime(Path p, FileTime t) { Do(p, s => Need(s).LastWriteTimeUtc = t.ToInstant().ToNet()); return p; }
	public static A ReadAttributes<A>(Path p, System.Type type, params LinkOption[] o) => type == typeof(PosixFileAttributes) && windows ? throw new System.NotSupportedException() : Try(p, s => (A)(object)new ReadOnce(s, o.Length == 0));
	public static object GetAttribute(Path p, string name, params LinkOption[] o) => name switch {
		"lastModifiedTime" => GetLastModifiedTime(p, o),
		"posix:permissions" => GetPosixFilePermissions(p, o),
		"dos:hidden" when windows => IsHidden(p),
		_ => throw new System.NotSupportedException(name)
	};
	public static Path SetAttribute(Path p, string name, object value, params LinkOption[] o) {
		if (name != "dos:hidden" || !windows) throw new System.NotSupportedException(name);
		Do(p, s => NetFile.SetAttributes(s, (bool)value ? NetFile.GetAttributes(s) | System.IO.FileAttributes.Hidden : NetFile.GetAttributes(s) & ~System.IO.FileAttributes.Hidden));
		return p;
	}
	public static Set<PosixFilePermission> GetPosixFilePermissions(Path p, params LinkOption[] o) => ReadAttributes<PosixFileAttributes>(p, typeof(PosixFileAttributes), o).Permissions();
	public static Path SetPosixFilePermissions(Path p, Set<PosixFilePermission> all) {
		if (windows) throw new System.NotSupportedException();
		Do(p, s => NetFile.SetUnixFileMode(s, all.Aggregate((System.IO.UnixFileMode)0, (m, x) => m | x.bit)));
		return p;
	}
	public static FileStore GetFileStore(Path p) => Exists(p) ? new(p.ToString()) : throw new NoSuchFileException(p.ToString());
	public static Path CreateFile(Path p, params FileAttribute<object>[] a) => p.ToFile().CreateNewFile() ? p : throw new FileAlreadyExistsException(p.ToString());
	public static Path CreateDirectory(Path p, params FileAttribute<object>[] a) {
		if (Exists(p, LinkOption.NOFOLLOW_LINKS)) throw new FileAlreadyExistsException(p.ToString());
		Do(p, s => NetDirectory.CreateDirectory(s));
		return p;
	}
	public static Path CreateDirectories(Path p, params FileAttribute<object>[] a) { Do(p, s => NetDirectory.CreateDirectory(s)); return p; }
	public static Path CreateLink(Path p, Path to) {
		if (Exists(p, LinkOption.NOFOLLOW_LINKS)) throw new FileAlreadyExistsException(p.ToString());
		Do(p, s => NetFile.CreateHardLink(s, to.ToString()));
		return p;
	}
	public static Path CreateSymbolicLink(Path p, Path to, params FileAttribute<object>[] a) {
		if (Exists(p, LinkOption.NOFOLLOW_LINKS)) throw new FileAlreadyExistsException(p.ToString());
		Do(p, s => NetFile.CreateSymbolicLink(s, to.ToString()));
		return p;
	}
	public static Path ReadSymbolicLink(Path p) => new(Try(p, s => Need(s).LinkTarget) ?? throw new NotLinkException(p.ToString()));
	public static void Delete(Path p) => Do(p, s => {
		System.IO.FileSystemInfo info = Need(s);
		if (info is System.IO.DirectoryInfo { LinkTarget: null } d && d.EnumerateFileSystemInfos().Any()) throw new DirectoryNotEmptyException(s);
		info.Delete();
	});
	public static bool DeleteIfExists(Path p) {
		if (File.Info(p.ToString()) == null) return false;
		Delete(p);
		return true;
	}
	public static Path Move(Path from, Path to, params CopyOption[] o) {
		bool replace = o.Contains(StandardCopyOption.REPLACE_EXISTING) || o.Contains(StandardCopyOption.ATOMIC_MOVE);
		Do(from, s => {
			System.IO.FileSystemInfo info = Need(s), there = File.Info(to.ToString());
			if (there != null && !replace) throw new FileAlreadyExistsException(to.ToString());
			if (info is System.IO.DirectoryInfo { LinkTarget: null } d) {
				if (there != null) Delete(to);
				d.MoveTo(to.ToString());
				return;
			}
			if (there is System.IO.DirectoryInfo { LinkTarget: null }) Delete(to);
			NetFile.Move(s, to.ToString(), replace);
		});
		return to;
	}
	public static Path Copy(Path from, Path to, params CopyOption[] o) {
		if (!o.Contains(StandardCopyOption.REPLACE_EXISTING) && Exists(to, LinkOption.NOFOLLOW_LINKS)) throw new FileAlreadyExistsException(to.ToString());
		Do(from, s => NetFile.Copy(s, to.ToString(), true));
		return to;
	}
	public static long Copy(InputStream from, Path to, params CopyOption[] o) {
		if (!o.Contains(StandardCopyOption.REPLACE_EXISTING) && Exists(to, LinkOption.NOFOLLOW_LINKS)) throw new FileAlreadyExistsException(to.ToString());
		using OutputStream @out = NewOutputStream(to);
		return from.TransferTo(@out);
	}
	public static long Copy(Path from, OutputStream to) {
		using InputStream @in = NewInputStream(from);
		return @in.TransferTo(to);
	}
	public static InputStream NewInputStream(Path p, params OpenOption[] o) => new NetInputStream(Try(p, s => new System.IO.FileStream(s, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete)));
	public static OutputStream NewOutputStream(Path p, params OpenOption[] o) => new NetOutputStream(Open(p, o.Length == 0 ? new OpenOption[] { StandardOpenOption.CREATE, StandardOpenOption.TRUNCATE_EXISTING } : o));
	public static BufferedReader NewBufferedReader(Path p, Charset cs) => new(new InputStreamReader(NewInputStream(p), cs));
	public static BufferedReader NewBufferedReader(Path p) => NewBufferedReader(p, StandardCharsets.UTF_8);
	public static byte[] ReadAllBytes(Path p) => Try(p, NetFile.ReadAllBytes);
	public static Stream<string> Lines(Path p) => NewBufferedReader(p).Lines();
	private static System.Collections.Generic.IEnumerable<Path> Children(Path p) => Try(p, s => {
		if (!NetDirectory.Exists(s)) throw NetPath.Exists(s) ? new FileSystemException(s, null, "Not a directory") : new NoSuchFileException(s);
		return p.ToFile().List() ?? throw new AccessDeniedException(s);
	}).Select(p.Resolve);
	public static Stream<Path> List(Path p) => new(Children(p));
	public static DirectoryStream<Path> NewDirectoryStream(Path p) => new(Children(p));
	public static DirectoryStream<Path> NewDirectoryStream(Path p, DirectoryStream.Filter<Path> f) => new(Children(p).Where(f.Accept));
	public static DirectoryStream<Path> NewDirectoryStream(Path p, string glob) => new(Children(p).Where(c => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(glob, c.GetFileName().ToString(), windows)));
	public static Stream<Path> Walk(Path p, params FileVisitOption[] o) {
		System.Collections.Generic.IEnumerable<Path> All(Path at) => IsDirectory(at, LinkOption.NOFOLLOW_LINKS) ? Children(at).SelectMany(All).Prepend(at) : new[] { at };
		return new(All(p));
	}
	public static Path WalkFileTree(Path p, FileVisitor<Path> v) => WalkFileTree(p, null, int.MaxValue, v);
	public static Path WalkFileTree(Path p, Set<FileVisitOption> o, int depth, FileVisitor<Path> v) {
		FileVisitResult Visit(Path at, int left) {
			ReadOnce a;
			try {
				a = new ReadOnce(at.ToString(), false);
			} catch (System.IO.IOException e) {
				return v.VisitFileFailed(at, e);
			}
			if (!a.IsDirectory() || left == 0) return v.VisitFile(at, a);
			FileVisitResult r = v.PreVisitDirectory(at, a);
			if (r != FileVisitResult.CONTINUE) return r == FileVisitResult.TERMINATE ? r : FileVisitResult.CONTINUE;
			System.Collections.Generic.IEnumerable<Path> all;
			try {
				all = Children(at);
			} catch (System.IO.IOException e) {
				return v.VisitFileFailed(at, e);
			}
			foreach (Path c in all) if (Visit(c, left - 1) == FileVisitResult.TERMINATE) return FileVisitResult.TERMINATE;
			return v.PostVisitDirectory(at, null);
		}
		Visit(p, depth);
		return p;
	}
}
