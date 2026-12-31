using System.Linq;
using NetFile = System.IO.File;
using NetDirectory = System.IO.Directory;
using NetPath = System.IO.Path;

namespace Sharpen;

public class InterruptedIOException : System.IO.IOException { public InterruptedIOException() { } public InterruptedIOException(string message) : base(message) { } }
public class SocketTimeoutException(string message) : InterruptedIOException(message) { }
public class InvalidObjectException(string message) : System.IO.IOException(message) { }
public class StreamCorruptedException(string message) : System.IO.IOException(message) { public StreamCorruptedException() : this(null) { } }
public class UnsupportedEncodingException(string message) : System.IO.IOException(message) { }
public class UncheckedIOException : RuntimeException {
	public UncheckedIOException(System.IO.IOException cause) : base(Throwables.TextOf(cause), cause) { }
	public UncheckedIOException(string message, System.IO.IOException cause) : base(message, cause) { }
}
/// <summary>Java writes only in classes that nothing uses here.</summary>
public abstract class ObjectInputStream : InputStream { public abstract int ReadInt(); public abstract long ReadLong(); }
public abstract class ObjectOutputStream : OutputStream { public abstract void WriteInt(int i); public abstract void WriteLong(long l); }

public abstract class InputStream : Closeable {
	/// <summary>This stream where .NET wants one. Closing that closes this.</summary>
	public static implicit operator System.IO.Stream(InputStream of) =>
		of == null ? null : of.GetType() == typeof(NetInputStream) ? ((NetInputStream)of).Net : new AsNet(of, null, owns: true);
	/// <summary>A stream of .NET where Java's is wanted. Closing this closes that.</summary>
	public static implicit operator InputStream(System.IO.Stream of) =>
		of == null ? null : of is AsNet { In: { } java } ? java : new NetInputStream(of);
	public abstract int Read();
	public virtual int Read(byte[] b) => Read(b, 0, b.Length);
	public virtual int Read(byte[] b, int off, int len) {
		if (len == 0) return 0;
		int c = Read();
		if (c < 0) return -1;
		b[off] = (byte)c;
		int n = 1;
		try {
			while (n < len && (c = Read()) >= 0) b[off + n++] = (byte)c;
		} catch (System.IO.IOException) {
			// As in Java: what was read counts, and the next call fails again.
		}
		return n;
	}
	public virtual long Skip(long n) {
		byte[] b = new byte[(int)System.Math.Clamp(n, 0, 8192)];
		long left = n;
		while (left > 0 && Read(b, 0, (int)System.Math.Min(b.Length, left)) is var r && r > 0) left -= r;
		return System.Math.Max(0, n) - System.Math.Max(0, left);
	}
	public virtual int Available() => 0;
	public virtual void Close() { }
	public virtual void Mark(int limit) { }
	public virtual void Reset() => throw new System.IO.IOException("mark/reset not supported");
	public virtual bool MarkSupported() => false;
	public virtual byte[] ReadAllBytes() => ReadNBytes(int.MaxValue);
	public virtual byte[] ReadNBytes(int len) {
		System.IO.MemoryStream all = new();
		byte[] b = new byte[System.Math.Min(len, 8192)];
		while (len > 0 && Read(b, 0, System.Math.Min(b.Length, len)) is var r && r > 0) {
			all.Write(b, 0, r);
			len -= r;
		}
		return all.ToArray();
	}
	public virtual int ReadNBytes(byte[] b, int off, int len) {
		int n = 0;
		while (n < len && Read(b, off + n, len - n) is var r && r > 0) n += r;
		return n;
	}
	public virtual long TransferTo(OutputStream to) {
		byte[] b = new byte[16384];
		long all = 0;
		for (int n; (n = Read(b, 0, b.Length)) > 0; all += n) to.Write(b, 0, n);
		return all;
	}
	public static InputStream NullInputStream() => new ByteArrayInputStream(System.Array.Empty<byte>());
}

public abstract class OutputStream : Closeable {
	private sealed class Null : OutputStream { public override void Write(int b) { } public override void Write(byte[] b, int off, int len) { } }
	/// <summary>This stream where .NET wants one. Closing that closes this.</summary>
	public static implicit operator System.IO.Stream(OutputStream of) =>
		of == null ? null : of.GetType() == typeof(NetOutputStream) ? ((NetOutputStream)of).Net : new AsNet(null, of, owns: true);
	/// <summary>A stream of .NET where Java's is wanted. Closing this closes that.</summary>
	public static implicit operator OutputStream(System.IO.Stream of) =>
		of == null ? null : of is AsNet { Out: { } java } ? java : new NetOutputStream(of);
	public abstract void Write(int b);
	public virtual void Write(byte[] b) => Write(b, 0, b.Length);
	public virtual void Write(byte[] b, int off, int len) {
		for (int i = 0; i < len; i++) Write(b[off + i]);
	}
	public virtual void Flush() { }
	public virtual void Close() { }
	public static OutputStream NullOutputStream() => new Null();
}

/// <summary>A stream of .NET.</summary>
public class NetInputStream(System.IO.Stream of) : InputStream {
	protected System.IO.Stream of = of;
	internal System.IO.Stream Net => of;
	public override int Read() => Guard.Try(of.ReadByte);
	public override int Read(byte[] b, int off, int len) => len == 0 ? 0 : Guard.Try(() => of.Read(b, off, len)) is var n && n == 0 ? -1 : n;
	public override void Close() => of.Dispose();
}
public class NetOutputStream(System.IO.Stream of) : OutputStream {
	protected System.IO.Stream of = of;
	internal System.IO.Stream Net => of;
	public override void Write(int b) => Write(new[] { (byte)b }, 0, 1);
	public override void Write(byte[] b, int off, int len) => Guard.Try(() => { of.Write(b, off, len); return 0; });
	public override void Flush() => Guard.Try(() => { of.Flush(); return 0; });
	public override void Close() => of.Dispose();
}
internal static class Guard {
	/// <summary>Calls the network or the file system; what fails gets the exception of Java.</summary>
	internal static T Try<T>(System.Func<T> body) {
		try {
			return body();
		} catch (System.IO.IOException e) when (e.InnerException is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.TimedOut or System.Net.Sockets.SocketError.WouldBlock }) {
			throw new SocketTimeoutException(e.Message);
		} catch (System.ObjectDisposedException e) {
			throw new System.IO.IOException("Stream Closed", e);
		} catch (System.UnauthorizedAccessException e) {
			throw new AccessDeniedException(e.Message);
		}
	}
}

public class FilterInputStream(InputStream @in) : InputStream {
	protected internal InputStream @in = @in;
	public override int Read() => @in.Read();
	public override int Read(byte[] b) => Read(b, 0, b.Length);
	public override int Read(byte[] b, int off, int len) => @in.Read(b, off, len);
	public override long Skip(long n) => @in.Skip(n);
	public override int Available() => @in.Available();
	public override void Close() => @in.Close();
	public override void Mark(int limit) => @in.Mark(limit);
	public override void Reset() => @in.Reset();
	public override bool MarkSupported() => @in.MarkSupported();
}
public class FilterOutputStream(OutputStream @out) : OutputStream {
	protected internal OutputStream @out = @out;
	public override void Write(int b) => @out.Write(b);
	public override void Flush() => @out.Flush();
	private bool closed;
	public override void Close() {
		if (closed) return;
		closed = true;
		try {
			Flush();
		} finally {
			@out.Close();
		}
	}
}

public class BufferedInputStream : FilterInputStream {
	private byte[] buf;
	private int pos, count, mark = -1, limit;
	public BufferedInputStream(InputStream @in) : this(@in, 8192) { }
	public BufferedInputStream(InputStream @in, int size) : base(@in) => buf = new byte[size];
	private bool Fill() {
		if (mark < 0) pos = count = 0;
		else if (pos >= buf.Length) {
			if (mark > 0) {
				System.Array.Copy(buf, mark, buf, 0, count - mark);
				(pos, count, mark) = (pos - mark, count - mark, 0);
			} else if (buf.Length >= limit) (mark, pos, count) = (-1, 0, 0);
			else System.Array.Resize(ref buf, System.Math.Min(buf.Length * 2, System.Math.Max(limit, buf.Length + 1)));
		}
		int n = @in.Read(buf, pos, buf.Length - pos);
		if (n <= 0) return false;
		count = pos + n;
		return true;
	}
	public override int Read() => pos < count || Fill() ? buf[pos++] : -1;
	public override int Read(byte[] b, int off, int len) {
		if (len == 0) return 0;
		int all = 0;
		do {
			if (pos >= count) {
				if (len - all >= buf.Length && mark < 0) {
					int direct = @in.Read(b, off + all, len - all);
					if (direct <= 0) break;
					all += direct;
					continue;
				}
				if (!Fill()) break;
			}
			int n = System.Math.Min(count - pos, len - all);
			System.Array.Copy(buf, pos, b, off + all, n);
			pos += n;
			all += n;
		} while (all < len && @in.Available() > 0);
		return all == 0 ? -1 : all;
	}
	public override long Skip(long n) {
		if (n <= 0) return 0;
		if (pos >= count) {
			if (mark < 0) return @in.Skip(n);
			if (!Fill()) return 0;
		}
		int now = (int)System.Math.Min(n, count - pos);
		pos += now;
		return now;
	}
	public override int Available() => count - pos + @in.Available();
	public override void Mark(int limit) => (this.limit, mark) = (limit, pos);
	public override void Reset() => pos = mark < 0 ? throw new System.IO.IOException("Resetting to invalid mark") : mark;
	public override bool MarkSupported() => true;
}
public class BufferedOutputStream(OutputStream @out, int size) : FilterOutputStream(@out) {
	private readonly byte[] buf = new byte[size];
	private int count;
	public BufferedOutputStream(OutputStream @out) : this(@out, 8192) { }
	private void FlushBuffer() {
		if (count > 0) @out.Write(buf, 0, count);
		count = 0;
	}
	public override void Write(int b) {
		if (count >= buf.Length) FlushBuffer();
		buf[count++] = (byte)b;
	}
	public override void Write(byte[] b, int off, int len) {
		if (len > buf.Length - count) FlushBuffer();
		if (len >= buf.Length) {
			@out.Write(b, off, len);
			return;
		}
		System.Array.Copy(b, off, buf, count, len);
		count += len;
	}
	public override void Flush() {
		FlushBuffer();
		@out.Flush();
	}
}
public class ByteArrayInputStream(byte[] buf, int off, int len) : InputStream {
	private int pos = off, mark = off;
	private readonly int count = System.Math.Min(off + len, buf.Length);
	public ByteArrayInputStream(byte[] buf) : this(buf, 0, buf.Length) { }
	public override int Read() => pos < count ? buf[pos++] : -1;
	public override int Read(byte[] b, int off, int len) {
		if (len == 0) return 0;
		int n = System.Math.Min(len, count - pos);
		if (n <= 0) return -1;
		System.Array.Copy(buf, pos, b, off, n);
		pos += n;
		return n;
	}
	public override long Skip(long n) {
		int now = (int)System.Math.Clamp(n, 0, count - pos);
		pos += now;
		return now;
	}
	public override int Available() => count - pos;
	public override void Mark(int limit) => mark = pos;
	public override void Reset() => pos = mark;
	public override bool MarkSupported() => true;
}
public class ByteArrayOutputStream : OutputStream {
	protected internal byte[] buf;
	protected internal int count;
	public ByteArrayOutputStream() : this(32) { }
	public ByteArrayOutputStream(int size) => buf = new byte[size];
	private void Need(int n) {
		if (count + n > buf.Length) System.Array.Resize(ref buf, System.Math.Max(buf.Length * 2, count + n));
	}
	public override void Write(int b) {
		Need(1);
		buf[count++] = (byte)b;
	}
	public override void Write(byte[] b, int off, int len) {
		Need(len);
		System.Array.Copy(b, off, buf, count, len);
		count += len;
	}
	public virtual void WriteTo(OutputStream to) => to.Write(buf, 0, count);
	public virtual void Reset() => count = 0;
	public virtual int Size() => count;
	public virtual byte[] ToByteArray() => buf[..count];
	public override string ToString() => StandardCharsets.UTF_8.encoding.GetString(buf, 0, count);
	public virtual string ToString(Charset cs) => cs.encoding.GetString(buf, 0, count);
	public virtual string ToString(string cs) => ToString(Charset.ForName(cs));
}

public class PipedInputStream : InputStream {
	protected internal byte[] buffer = new byte[1024];
	private int start, count;
	private bool ended, closed;
	private void Wait() {
		try {
			System.Threading.Monitor.Wait(this);
		} catch (System.Threading.ThreadInterruptedException) {
			throw new InterruptedIOException();
		}
	}
	public PipedInputStream() { }
	public const int PIPE_SIZE = 1024;
	public PipedInputStream(int size) => buffer = new byte[size];
	public PipedInputStream(PipedOutputStream from) => from.to = this;
	internal void Receive(byte[] b, int off, int len) {
		lock (this)
			while (len > 0) {
				if (closed) throw new System.IO.IOException("Pipe closed");
				if (count == buffer.Length) {
					Wait();
					continue;
				}
				int at = (start + count) % buffer.Length, n = System.Math.Min(len, System.Math.Min(buffer.Length - count, buffer.Length - at));
				System.Array.Copy(b, off, buffer, at, n);
				count += n;
				off += n;
				len -= n;
				System.Threading.Monitor.PulseAll(this);
			}
	}
	internal void End() {
		lock (this) {
			ended = true;
			System.Threading.Monitor.PulseAll(this);
		}
	}
	public override int Read() {
		byte[] one = new byte[1];
		return Read(one, 0, 1) < 0 ? -1 : one[0];
	}
	public override int Read(byte[] b, int off, int len) {
		if (len == 0) return 0;
		lock (this) {
			while (count == 0) {
				if (closed) throw new System.IO.IOException("Pipe closed");
				if (ended) return -1;
				Wait();
			}
			int n = System.Math.Min(len, System.Math.Min(count, buffer.Length - start));
			System.Array.Copy(buffer, start, b, off, n);
			start = (start + n) % buffer.Length;
			count -= n;
			System.Threading.Monitor.PulseAll(this);
			return n;
		}
	}
	public override int Available() { lock (this) return count; }
	public override void Close() {
		lock (this) {
			closed = true;
			System.Threading.Monitor.PulseAll(this);
		}
	}
}
public class PipedOutputStream(PipedInputStream to) : OutputStream {
	internal PipedInputStream to = to;
	public PipedOutputStream() : this(null) { }
	public override void Write(int b) => to.Receive(new[] { (byte)b }, 0, 1);
	public override void Write(byte[] b, int off, int len) => to.Receive(b, off, len);
	public override void Close() => to.End();
}

public interface DataInput {
	bool ReadBoolean(); byte ReadByte(); char ReadChar(); double ReadDouble(); float ReadFloat(); void ReadFully(byte[] b); void ReadFully(byte[] b, int off, int len);
	int ReadInt(); string ReadLine(); long ReadLong(); short ReadShort(); string ReadUTF(); int ReadUnsignedByte(); int ReadUnsignedShort(); int SkipBytes(int n);
}
public interface DataOutput {
	void Write(int b); void Write(byte[] b); void Write(byte[] b, int off, int len); void WriteBoolean(bool v); void WriteByte(int v); void WriteBytes(string s); void WriteChar(int v); void WriteChars(string s);
	void WriteDouble(double v); void WriteFloat(float v); void WriteInt(int v); void WriteLong(long v); void WriteShort(int v); void WriteUTF(string s);
}

public abstract class Reader : Closeable {
	public abstract int Read(char[] b, int off, int len);
	public virtual int Read() {
		char[] one = new char[1];
		return Read(one, 0, 1) < 0 ? -1 : one[0];
	}
	public virtual int Read(char[] b) => Read(b, 0, b.Length);
	public virtual long Skip(long n) {
		long all = 0;
		while (all < n && Read() >= 0) all++;
		return all;
	}
	public virtual bool MarkSupported() => false;
	public virtual void Mark(int limit) => throw new System.IO.IOException("mark() not supported");
	public virtual void Reset() => throw new System.IO.IOException("reset() not supported");
	public virtual void Close() { }
}
public class InputStreamReader(InputStream @in, Charset cs) : Reader {
	private readonly System.Text.Decoder decoder = cs.encoding.GetDecoder();
	private readonly byte[] bytes = new byte[8192];
	private readonly char[] chars = new char[cs.encoding.GetMaxCharCount(8192)];
	private int pos, count;
	public override int Read(char[] b, int off, int len) {
		if (len == 0) return 0;
		while (pos == count) {
			int n = @in.Read(bytes, 0, bytes.Length);
			(pos, count) = (0, decoder.GetChars(bytes, 0, System.Math.Max(0, n), chars, 0, n < 0));
			if (n < 0 && count == 0) return -1;
		}
		int now = System.Math.Min(len, count - pos);
		System.Array.Copy(chars, pos, b, off, now);
		pos += now;
		return now;
	}
	public override void Close() => @in.Close();
}
public class StringReader(string s) : Reader {
	private int pos, mark;
	public override int Read(char[] b, int off, int len) {
		int n = System.Math.Min(len, s.Length - pos);
		if (n <= 0) return len == 0 ? 0 : -1;
		s.CopyTo(pos, b, off, n);
		pos += n;
		return n;
	}
	public override bool MarkSupported() => true;
	public override void Mark(int limit) => mark = pos;
	public override void Reset() => pos = mark;
}
public class BufferedReader(Reader of) : Reader {
	public BufferedReader(Reader of, int size) : this(of) { }
	private readonly System.Collections.Generic.List<char> kept = new();
	private readonly char[] chars = new char[8192];
	private int pos, count, replay = -1;
	private bool marked;
	private bool Fill() => pos < count || ((pos, count) = (0, System.Math.Max(0, of.Read(chars, 0, chars.Length)))) is var _ && count > 0;
	public override int Read() {
		if (replay >= 0) {
			if (replay < kept.Count) return kept[replay++];
			replay = -1;
		}
		if (!Fill()) return -1;
		char c = chars[pos++];
		if (marked) kept.Add(c);
		return c;
	}
	public override int Read(char[] b, int off, int len) {
		int n = 0;
		while (n < len && (n == 0 || pos < count || replay >= 0 && replay < kept.Count) && Read() is var c && c >= 0) b[off + n++] = (char)c;
		return n == 0 && len > 0 ? -1 : n;
	}
	public virtual string ReadLine() {
		int c = Read();
		if (c < 0) return null;
		System.Text.StringBuilder line = new();
		for (; c >= 0 && c != '\n' && c != '\r'; c = Read()) line.Append((char)c);
		if (c == '\r' && !(replay >= 0 && replay < kept.Count) && Fill() && chars[pos] == '\n') Read();
		else if (c == '\r' && replay >= 0 && replay < kept.Count && kept[replay] == '\n') replay++;
		return line.ToString();
	}
	public virtual Stream<string> Lines() {
		System.Collections.Generic.IEnumerable<string> All() {
			while (ReadLine() is { } line) yield return line;
		}
		return new Stream<string>(All()).OnClose(Close);
	}
	public override bool MarkSupported() => true;
	public override void Mark(int limit) {
		if (replay >= 0) kept.RemoveRange(0, replay);
		else kept.Clear();
		replay = replay >= 0 && kept.Count > 0 ? 0 : -1;
		marked = true;
	}
	public override void Reset() => replay = marked ? 0 : throw new System.IO.IOException("Stream not marked");
	public override void Close() => of.Close();
}

public abstract class Writer : Closeable, Appendable {
	Appendable Appendable.Append(CharSequence s) => Append(s);
	Appendable Appendable.Append(char c) => Append(c);
	public abstract void Write(char[] b, int off, int len);
	public abstract void Flush();
	public abstract void Close();
	public virtual void Write(int c) => Write(new[] { (char)c }, 0, 1);
	public virtual void Write(char[] b) => Write(b, 0, b.Length);
	public virtual void Write(string s) => Write(s.ToCharArray(), 0, s.Length);
	public virtual void Write(string s, int off, int len) => Write(s.ToCharArray(), off, len);
	public virtual Writer Append(char c) { Write(c); return this; }
	public virtual Writer Append(CharSequence s) { Write(s.ToString()); return this; }
}
public class OutputStreamWriter(OutputStream @out, Charset cs) : Writer {
	private readonly System.Text.Encoder encoder = cs.encoding.GetEncoder();
	private void Send(char[] b, int off, int len, bool end) {
		byte[] bytes = new byte[encoder.GetByteCount(b, off, len, end)];
		int n = encoder.GetBytes(b, off, len, bytes, 0, end);
		if (n > 0) @out.Write(bytes, 0, n);
	}
	public override void Write(char[] b, int off, int len) => Send(b, off, len, false);
	public override void Flush() => @out.Flush();
	public override void Close() {
		Send(System.Array.Empty<char>(), 0, 0, true);
		@out.Close();
	}
}
public class BufferedWriter(Writer of) : Writer {
	public override void Write(char[] b, int off, int len) => of.Write(b, off, len);
	public override void Flush() => of.Flush();
	public override void Close() => of.Close();
	public virtual void NewLine() => Write(System.Environment.NewLine);
}
public class StringWriter : Writer {
	private readonly System.Text.StringBuilder all = new();
	public override void Write(char[] b, int off, int len) => all.Append(b, off, len);
	public override void Flush() { }
	public override void Close() { }
	public override string ToString() => all.ToString();
}
public class PrintWriter(Writer of) : Writer {
	public PrintWriter(File f, string charset) : this(new OutputStreamWriter(new FileOutputStream(f), Charset.ForName(charset))) { }
	public PrintWriter(File f, Charset charset) : this(new OutputStreamWriter(new FileOutputStream(f), charset)) { }
	public override void Write(char[] b, int off, int len) => of.Write(b, off, len);
	public override void Flush() => of.Flush();
	public override void Close() => of.Close();
	public virtual void Print(object o) => Write(Strings.Of(o));
	public virtual void Println() => Write(System.Environment.NewLine);
	public virtual void Println(object o) => Write(Strings.Of(o) + System.Environment.NewLine);
	public virtual void Println(string s) => Write(Strings.Of(s) + System.Environment.NewLine);
	public virtual PrintWriter Printf(string format, params object[] all) { Write(Strings.Format(format, all)); return this; }
}
public class PrintStream(OutputStream @out) : FilterOutputStream(@out) {
	public PrintStream(OutputStream @out, bool flush) : this(@out) { }
	public PrintStream(OutputStream @out, bool flush, Charset cs) : this(@out) { }
	public virtual void Print(object o) => Write(Strings.GetBytes(Strings.Of(o)));
	public virtual void Println() => Print(System.Environment.NewLine);
	public virtual void Println(object o) => Print(Strings.Of(o) + System.Environment.NewLine);
	public virtual void Println(string s) => Print(Strings.Of(s) + System.Environment.NewLine);
	public virtual PrintStream Printf(string format, params object[] all) { Print(Strings.Format(format, all)); return this; }
}

public class FileDescriptor(System.IO.FileStream of) {
	public static readonly FileDescriptor @out = new(null);
	internal readonly System.IO.FileStream of = of;
	public void Sync() => of?.Flush(true);
}
public class FileInputStream : InputStream {
	private readonly System.IO.FileStream of;
	public FileInputStream(string name) : this(new File(name)) { }
	public FileInputStream(File f) => of = File.Open(f, System.IO.FileMode.Open, System.IO.FileAccess.Read);
	public override int Read() => of.ReadByte();
	public override int Read(byte[] b, int off, int len) => len == 0 ? 0 : Guard.Try(() => of.Read(b, off, len)) is var n && n == 0 ? -1 : n;
	public override long Skip(long n) {
		of.Seek(n, System.IO.SeekOrigin.Current);
		return n;
	}
	public override int Available() => (int)System.Math.Clamp(of.Length - of.Position, 0, int.MaxValue);
	public virtual FileChannel GetChannel() => new(of);
	public virtual FileDescriptor GetFD() => new(of);
	public override void Close() => of.Dispose();
}
public class FileOutputStream : OutputStream {
	private readonly System.IO.FileStream of;
	public FileOutputStream(string name) : this(new File(name)) { }
	public FileOutputStream(File f) : this(f, false) { }
	public FileOutputStream(File f, bool append) => of = File.Open(f, append ? System.IO.FileMode.Append : System.IO.FileMode.Create, System.IO.FileAccess.Write);
	public FileOutputStream(FileDescriptor fd) => of = fd.of ?? new System.IO.FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(1, false), System.IO.FileAccess.Write);
	public override void Write(int b) => of.WriteByte((byte)b);
	public override void Write(byte[] b, int off, int len) => Guard.Try(() => { of.Write(b, off, len); of.Flush(); return 0; });
	public override void Flush() => of.Flush();
	public virtual FileChannel GetChannel() => new(of);
	public virtual FileDescriptor GetFD() => new(of);
	public override void Close() => of.Dispose();
}
public class RandomAccessFile : Closeable {
	private readonly System.IO.FileStream of;
	public RandomAccessFile(File f, string mode) => of = File.Open(f, mode == "r" ? System.IO.FileMode.Open : System.IO.FileMode.OpenOrCreate, mode == "r" ? System.IO.FileAccess.Read : System.IO.FileAccess.ReadWrite);
	public virtual FileChannel GetChannel() => new(of);
	public virtual FileDescriptor GetFD() => new(of);
	public virtual long GetFilePointer() => of.Position;
	public virtual long Length() => of.Length;
	public virtual void SetLength(long n) => of.SetLength(n);
	public virtual void Seek(long at) => of.Position = at;
	public virtual int Read() => of.ReadByte();
	public virtual int Read(byte[] b) => Read(b, 0, b.Length);
	public virtual int Read(byte[] b, int off, int len) => len == 0 ? 0 : Guard.Try(() => of.Read(b, off, len)) is var n && n == 0 ? -1 : n;
	public virtual void ReadFully(byte[] b, int off, int len) => of.ReadExactly(b, off, len);
	public virtual void Write(byte[] b) => of.Write(b);
	public virtual void Write(int b) => of.WriteByte((byte)b);
	public virtual void Write(byte[] b, int off, int len) => of.Write(b, off, len);
	public virtual void Close() => of.Dispose();
}

public interface FilenameFilter { bool Accept(File directory, string name); }
public sealed class FilenameFilterLambda(System.Func<File, string, bool> body) : FilenameFilter { public bool Accept(File d, string n) => body(d, n); }

public class File : Comparable<File> {
	private static readonly bool windows = System.OperatingSystem.IsWindows();
	public static readonly string separator = NetPath.DirectorySeparatorChar.ToString(), pathSeparator = NetPath.PathSeparator.ToString();
	public static readonly char separatorChar = NetPath.DirectorySeparatorChar;
	private readonly string path;

	public File(string path) => this.path = Clean(path);
	public File(URI at) : this(new System.Uri(at.ToString()).LocalPath) { }
	public File(string parent, string child) => path = parent == null ? Clean(child) : Join(Clean(parent), Clean(child));
	public File(File parent, string child) : this(parent?.path, child) { }
	private static string Join(string a, string b) => b.Length == 0 ? a : a.Length == 0 ? separator + b.TrimStart(separatorChar) : a.TrimEnd(separatorChar) + separator + b.TrimStart(separatorChar);
	private static string Clean(string p) {
		if (windows) p = p.Replace('/', '\\');
		System.Text.StringBuilder all = new();
		for (int i = 0; i < p.Length; i++) if (p[i] != separatorChar || all.Length == 0 || all[^1] != separatorChar || windows && i == 1) all.Append(p[i]);
		string text = all.ToString();
		return text.Length > (NetPath.GetPathRoot(text)?.Length ?? 0) ? text.TrimEnd(separatorChar) : text;
	}

	internal static System.IO.FileStream Open(File f, System.IO.FileMode mode, System.IO.FileAccess access) {
		try {
			if (NetDirectory.Exists(f.path)) throw new System.IO.FileNotFoundException(f.path + " (Is a directory)");
			return new System.IO.FileStream(f.path, mode, access, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete, access == System.IO.FileAccess.Read ? 4096 : 1);
		} catch (System.Exception e) when (e is System.IO.DirectoryNotFoundException or System.UnauthorizedAccessException || e is System.IO.FileNotFoundException && e.Message != f.path) {
			throw new System.IO.FileNotFoundException(f.path + (e is System.UnauthorizedAccessException ? " (Permission denied)" : " (No such file or directory)"), e);
		}
	}
	/// <summary>What the operating system knows, or null.</summary>
	internal static System.IO.FileSystemInfo Info(string path) {
		System.IO.FileInfo file = new(path);
		if (file.Exists || file.LinkTarget != null) return (file.Attributes & System.IO.FileAttributes.Directory) != 0 ? new System.IO.DirectoryInfo(path) : file;
		System.IO.DirectoryInfo directory = new(path);
		return directory.Exists ? directory : null;
	}

	public string GetPath() => path;
	public string GetName() => path[(path.LastIndexOf(separatorChar) + 1)..];
	public string GetParent() {
		int at = path.LastIndexOf(separatorChar), root = NetPath.GetPathRoot(path)?.Length ?? 0;
		return at < root ? path.Length > root && root > 0 ? path[..root] : null : path[..at];
	}
	public File GetParentFile() => GetParent() is { } p ? new File(p) : null;
	public bool IsAbsolute() => NetPath.IsPathFullyQualified(path);
	public string GetAbsolutePath() => IsAbsolute() ? path : path.Length == 0 ? System.Environment.CurrentDirectory : Join(System.Environment.CurrentDirectory, path);
	public File GetAbsoluteFile() => new(GetAbsolutePath());
	public string GetCanonicalPath() => Files.Real(NetPath.GetFullPath(GetAbsolutePath()), false);
	public File GetCanonicalFile() => new(GetCanonicalPath());
	public Path ToPath() => new(path);
	public URI ToURI() => new(new System.Uri(GetAbsolutePath() + (IsDirectory() ? separator : "")).AbsoluteUri);
	/// <summary>A link to nothing exists for .NET, but not for Java.</summary>
	internal static bool Exists(string path) => NetPath.Exists(path) && (Info(path)?.LinkTarget == null || Reaches(path));
	private static bool Reaches(string path) {
		try {
			return new System.IO.FileInfo(path).ResolveLinkTarget(true)?.Exists == true || NetDirectory.Exists(path);
		} catch (System.IO.IOException) {
			return false;
		}
	}
	public bool Exists() => Exists(path);
	public bool IsFile() => NetFile.Exists(path) && Exists(path);
	public bool IsDirectory() => NetDirectory.Exists(path);
	public bool IsHidden() => windows ? (Info(path)?.Attributes ?? 0).HasFlag(System.IO.FileAttributes.Hidden) : GetName().StartsWith('.');
	public bool CanRead() => Exists();
	public bool CanWrite() => Exists() && (windows ? (NetFile.GetAttributes(path) & System.IO.FileAttributes.ReadOnly) == 0 : (NetFile.GetUnixFileMode(path) & (System.IO.UnixFileMode)0b010010010) != 0);
	public bool CanExecute() => Exists() && (windows || (NetFile.GetUnixFileMode(path) & (System.IO.UnixFileMode)0b001001001) != 0);
	private static bool Done(System.Action body) {
		try {
			body();
			return true;
		} catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) {
			return false;
		}
	}
	private bool Mode(System.IO.UnixFileMode bits, bool on) => Exists() && Done(() => NetFile.SetUnixFileMode(path, on ? NetFile.GetUnixFileMode(path) | bits : NetFile.GetUnixFileMode(path) & ~bits));
	public bool SetExecutable(bool on) => SetExecutable(on, true);
	public bool SetExecutable(bool on, bool owner) => windows ? on : Mode((System.IO.UnixFileMode)(owner ? 0b001000000 : 0b001001001), on);
	public bool SetWritable(bool on, bool owner) => windows ? SetWritable(on) : Mode((System.IO.UnixFileMode)(owner ? 0b010000000 : 0b010010010), on);
	public bool SetReadable(bool on) => SetReadable(on, true);
	public bool SetReadable(bool on, bool owner) => windows ? on : Mode((System.IO.UnixFileMode)(owner ? 0b100000000 : 0b100100100), on);
	public bool SetWritable(bool on) => windows ? Done(() => NetFile.SetAttributes(path, on ? NetFile.GetAttributes(path) & ~System.IO.FileAttributes.ReadOnly : NetFile.GetAttributes(path) | System.IO.FileAttributes.ReadOnly)) : Mode((System.IO.UnixFileMode)(on ? 0b010000000 : 0b010010010), on);
	public bool SetReadOnly() => SetWritable(false);
	public bool CreateNewFile() {
		try {
			new System.IO.FileStream(path, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write).Dispose();
			return true;
		} catch (System.IO.IOException) when (NetPath.Exists(path)) {
			return false;
		} catch (System.UnauthorizedAccessException e) {
			throw NetPath.Exists(path) && NetDirectory.Exists(path) ? new System.IO.IOException("File exists", e) : new System.IO.IOException("Permission denied", e);
		}
	}
	public bool Delete() {
		System.IO.FileSystemInfo info = Info(path);
		return info != null && Done(info.Delete);
	}
	public void DeleteOnExit() => System.AppDomain.CurrentDomain.ProcessExit += (_, _) => Delete();
	public bool Mkdir() => !Exists() && (GetAbsoluteFile().GetParentFile()?.IsDirectory() ?? true) && Done(() => NetDirectory.CreateDirectory(path));
	public bool Mkdirs() => !Exists() && Done(() => NetDirectory.CreateDirectory(path));
	public bool RenameTo(File to) => Done(() => {
		if (IsDirectory()) NetDirectory.Move(path, to.path);
		else NetFile.Move(path, to.path, true);
	});
	public long Length() => new System.IO.FileInfo(path) is { Exists: true } f ? (f.ResolveLinkTarget(true) as System.IO.FileInfo ?? f).Length : 0;
	public long LastModified() => Exists() ? new System.DateTimeOffset(NetFile.GetLastWriteTimeUtc(path)).ToUnixTimeMilliseconds() : 0;
	public bool SetLastModified(long millis) => Done(() => NetFile.SetLastWriteTimeUtc(path, System.DateTimeOffset.FromUnixTimeMilliseconds(millis).UtcDateTime));
	public string[] List() {
		try {
			return IsDirectory() ? new System.IO.DirectoryInfo(path.Length == 0 ? "." : path).EnumerateFileSystemInfos("*", new System.IO.EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).Select(f => f.Name).ToArray() : null;
		} catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) {
			return null;
		}
	}
	public string[] List(FilenameFilter f) => List()?.Where(n => f == null || f.Accept(this, n)).ToArray();
	public File[] ListFiles() => List()?.Select(n => new File(this, n)).ToArray();
	public File[] ListFiles(FilenameFilter f) => List(f)?.Select(n => new File(this, n)).ToArray();
	public static File CreateTempFile(string prefix, string suffix) => CreateTempFile(prefix, suffix, null);
	public static File CreateTempFile(string prefix, string suffix, File directory) {
		while (true) {
			File f = new(directory?.path ?? NetPath.GetTempPath(), prefix + System.Random.Shared.NextInt64() + (suffix ?? ".tmp"));
			if (f.CreateNewFile()) return f;
		}
	}
	public int CompareTo(File other) => string.CompareOrdinal(path, other.path);
	public override bool Equals(object o) => o is File f && string.Equals(path, f.path, windows ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal);
	public override int GetHashCode() => windows ? System.StringComparer.OrdinalIgnoreCase.GetHashCode(path) : path.GetHashCode();
	public override string ToString() => path;
}

/// <summary>A stream of Java as one of .NET.</summary>
internal sealed class AsNet(InputStream @in, OutputStream @out, bool owns = false) : System.IO.Stream {
	internal InputStream In => @in;
	internal OutputStream Out => @out;
	public override bool CanRead => @in != null;
	public override bool CanWrite => @out != null;
	public override bool CanSeek => false;
	public override long Length => throw new System.NotSupportedException();
	public override long Position { get => throw new System.NotSupportedException(); set => throw new System.NotSupportedException(); }
	// The end is -1 in Java and 0 in .NET.
	public override int Read(byte[] b, int off, int len) => System.Math.Max(0, @in.Read(b, off, len));
	public override void Write(byte[] b, int off, int len) => @out.Write(b, off, len);
	public override void Flush() => @out?.Flush();
	public override long Seek(long n, System.IO.SeekOrigin from) => throw new System.NotSupportedException();
	public override void SetLength(long n) => throw new System.NotSupportedException();
	protected override void Dispose(bool disposing) {
		if (disposing && owns) {
			@in?.Close();
			@out?.Close();
		}
		base.Dispose(disposing);
	}
}
