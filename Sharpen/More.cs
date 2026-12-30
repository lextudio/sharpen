using System.Linq;

namespace Sharpen;

public interface EventListener { }
public interface Appendable { Appendable Append(CharSequence s); Appendable Append(char c); Appendable Append(string s) => Append(Strings.Chars(s)); }
public interface BooleanSupplier { bool GetAsBoolean(); }
public sealed class BooleanSupplierLambda(System.Func<bool> body) : BooleanSupplier { public bool GetAsBoolean() => body(); }
public interface BiPredicate<T, U> { bool Test(T t, U u); BiPredicate<T, U> Negate() => new BiPredicateLambda<T, U>((t, u) => !Test(t, u)); }
public sealed class BiPredicateLambda<T, U>(System.Func<T, U, bool> body) : BiPredicate<T, U> { public bool Test(T t, U u) => body(t, u); }
public interface LongConsumer { void Accept(long value); }
public sealed class LongConsumerLambda(System.Action<long> body) : LongConsumer { public void Accept(long value) => body(value); }

public class FilterReader(Reader @in) : Reader {
	protected internal Reader @in = @in;
	public override int Read(char[] b, int off, int len) => @in.Read(b, off, len);
	public override void Close() => @in.Close();
}
public class FilterWriter(Writer @out) : Writer {
	protected internal Writer @out = @out;
	public override void Write(char[] b, int off, int len) => @out.Write(b, off, len);
	public override void Flush() => @out.Flush();
	public override void Close() => @out.Close();
}

/// <summary>The levels of java.util.logging.</summary>
public class Level(string name, int value) {
	public static readonly Level OFF = new("OFF", int.MaxValue), SEVERE = new("SEVERE", 1000), WARNING = new("WARNING", 900), INFO = new("INFO", 800), CONFIG = new("CONFIG", 700), FINE = new("FINE", 500), FINER = new("FINER", 400), FINEST = new("FINEST", 300), ALL = new("ALL", int.MinValue);
	public string GetName() => name;
	public int IntValue() => value;
	public override bool Equals(object o) => o is Level l && l.IntValue() == value;
	public override int GetHashCode() => value;
	public override string ToString() => name;
}

public static class AbstractMap {
	public class SimpleImmutableEntry<K, V>(K key, V value) : Map.Entry<K, V> {
		public SimpleImmutableEntry(Map.Entry<K, V> e) : this(e.GetKey(), e.GetValue()) { }
		public virtual K GetKey() => key;
		public virtual V GetValue() => value;
		public virtual V SetValue(V value) => throw new System.NotSupportedException();
		public override bool Equals(object o) => o is Map.Entry<K, V> e && object.Equals(key, e.GetKey()) && object.Equals(value, e.GetValue());
		public override int GetHashCode() => (key?.GetHashCode() ?? 0) ^ (value?.GetHashCode() ?? 0);
		public override string ToString() => Strings.Of(key) + "=" + Strings.Of(value);
	}
}

public interface InvocationHandler { object Invoke(object proxy, Method method, object[] arguments); }
public class UndeclaredThrowableException(System.Exception cause) : RuntimeException(cause?.Message, cause) { public virtual System.Exception GetUndeclaredThrowable() => InnerException; }

public class UserPrincipalNotFoundException(string name) : System.IO.IOException(name) { }
public interface UserPrincipal : Principal { }
public interface GroupPrincipal : UserPrincipal { }
public class AclEntryType : Enum {
	private static AclEntryType Make(string name, int n) => (AclEntryType)new AclEntryType().Init(name, n);
	public static readonly AclEntryType ALLOW = Make("ALLOW", 0), DENY = Make("DENY", 1), AUDIT = Make("AUDIT", 2), ALARM = Make("ALARM", 3);
}
public class AclEntryFlag : Enum {
	private static AclEntryFlag Make(string name, int n) => (AclEntryFlag)new AclEntryFlag().Init(name, n);
	public static readonly AclEntryFlag FILE_INHERIT = Make("FILE_INHERIT", 0), DIRECTORY_INHERIT = Make("DIRECTORY_INHERIT", 1), NO_PROPAGATE_INHERIT = Make("NO_PROPAGATE_INHERIT", 2), INHERIT_ONLY = Make("INHERIT_ONLY", 3);
}
public class AclEntryPermission : Enum {
	private static AclEntryPermission Make(string name, int n) => (AclEntryPermission)new AclEntryPermission().Init(name, n);
	public static readonly AclEntryPermission READ_DATA = Make("READ_DATA", 0), WRITE_DATA = Make("WRITE_DATA", 1), APPEND_DATA = Make("APPEND_DATA", 2), READ_NAMED_ATTRS = Make("READ_NAMED_ATTRS", 3), WRITE_NAMED_ATTRS = Make("WRITE_NAMED_ATTRS", 4), EXECUTE = Make("EXECUTE", 5),
		DELETE_CHILD = Make("DELETE_CHILD", 6), READ_ATTRIBUTES = Make("READ_ATTRIBUTES", 7), WRITE_ATTRIBUTES = Make("WRITE_ATTRIBUTES", 8), DELETE = Make("DELETE", 9), READ_ACL = Make("READ_ACL", 10), WRITE_ACL = Make("WRITE_ACL", 11), WRITE_OWNER = Make("WRITE_OWNER", 12), SYNCHRONIZE = Make("SYNCHRONIZE", 13),
		LIST_DIRECTORY = READ_DATA, ADD_FILE = WRITE_DATA, ADD_SUBDIRECTORY = APPEND_DATA;
}
public sealed class AclEntry {
	private AclEntryType type; private UserPrincipal who; private Set<AclEntryPermission> may = new HashSet<AclEntryPermission>(); private Set<AclEntryFlag> flags = new HashSet<AclEntryFlag>();
	private AclEntry() { }
	public AclEntryType Type() => type;
	public UserPrincipal Principal() => who;
	public Set<AclEntryPermission> Permissions() => new HashSet<AclEntryPermission>(may);
	public Set<AclEntryFlag> Flags() => new HashSet<AclEntryFlag>(flags);
	public static Builder NewBuilder() => new();
	public sealed class Builder {
		private readonly AclEntry e = new();
		public Builder SetType(AclEntryType t) { e.type = t; return this; }
		public Builder SetPrincipal(UserPrincipal p) { e.who = p; return this; }
		public Builder SetPermissions(Set<AclEntryPermission> p) { e.may = new HashSet<AclEntryPermission>(p); return this; }
		public Builder SetFlags(Set<AclEntryFlag> f) { e.flags = new HashSet<AclEntryFlag>(f); return this; }
		public AclEntry Build() => new() { type = e.type, who = e.who, may = e.may, flags = e.flags };
	}
}
public class SynchronousQueue<E> : LinkedBlockingQueue<E> { }
public abstract class TimerTask : Runnable {
	internal bool cancelled;
	public abstract void Run();
	public virtual bool Cancel() {
		bool first = !cancelled;
		cancelled = true;
		return first;
	}
}

public interface AclFileAttributeView : FileAttributeView { List<AclEntry> GetAcl(); void SetAcl(List<AclEntry> acl); UserPrincipal GetOwner(); }
public class RemoteException : System.IO.IOException { public RemoteException(string message) : base(message) { } public RemoteException(string message, System.Exception cause) : base(message, cause) { } }
public class ServerException : RemoteException { public ServerException(string message) : base(message) { } public ServerException(string message, System.Exception cause) : base(message, cause) { } }
public class CredentialException(string message) : GeneralSecurityException(message) { }
public class FailedLoginException(string message) : GeneralSecurityException(message) { }
public class WriteAbortedException(string message, System.Exception cause) : System.IO.IOException(message, cause) { }
public class UnknownServiceException(string message) : System.IO.IOException(message) { }
public class IOError(System.Exception cause) : System.Exception(cause?.Message, cause) { }

public class StringTokenizer(string text, string between) {
	private int at;
	public StringTokenizer(string text) : this(text, " \t\n\r\f") { }
	public virtual bool HasMoreTokens() {
		while (at < text.Length && between.Contains(text[at])) at++;
		return at < text.Length;
	}
	public virtual string NextToken() {
		if (!HasMoreTokens()) throw new NoSuchElementException();
		int from = at;
		while (at < text.Length && !between.Contains(text[at])) at++;
		return text[from..at];
	}
	public virtual int CountTokens() => text.Split(between.ToCharArray(), System.StringSplitOptions.RemoveEmptyEntries).Length;
}

/// <summary>The message of slf4j with its arguments in it.</summary>
public sealed class FormattingTuple(string message, System.Exception cause) {
	public string GetMessage() => message;
	public System.Exception GetThrowable() => cause;
}
public static class MessageFormatter {
	public static FormattingTuple ArrayFormat(string pattern, object[] all, System.Exception cause = null) {
		if (pattern == null || all == null) return new(pattern, cause);
		System.Text.StringBuilder text = new();
		int at = 0;
		foreach (object one in all) {
			int next = pattern.IndexOf("{}", at, System.StringComparison.Ordinal);
			if (next < 0) break;
			text.Append(pattern, at, next - at).Append(Strings.Of(one));
			at = next + 2;
		}
		return new(text.Append(pattern, at, pattern.Length - at).ToString(), cause);
	}
}

public static class Base64 {
	public sealed class Encoder(int line = 0) {
		public byte[] Encode(byte[] b) => System.Text.Encoding.ASCII.GetBytes(EncodeToString(b));
		public string EncodeToString(byte[] b) {
			string all = System.Convert.ToBase64String(b);
			return line == 0 ? all : string.Join("\r\n", all.Chunk(line).Select(c => new string(c)));
		}
	}
	public sealed class Decoder(bool mime = false) {
		public byte[] Decode(byte[] b) => Decode(System.Text.Encoding.Latin1.GetString(b));
		public byte[] Decode(string s) {
			if (mime) s = string.Concat(s.Where(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '='));
			else if (s.Any(char.IsWhiteSpace)) throw new System.ArgumentException("Illegal base64 character");
			if (s.Length % 4 != 0) s = s.PadRight((s.Length + 3) / 4 * 4, '=');
			try {
				return System.Convert.FromBase64String(s);
			} catch (System.FormatException e) {
				throw new System.ArgumentException(e.Message);
			}
		}
	}
	private static readonly Encoder encoder = new(), mimeEncoder = new(76);
	private static readonly Decoder decoder = new(), mimeDecoder = new(true);
	public static Encoder GetEncoder() => encoder;
	public static Encoder GetMimeEncoder() => mimeEncoder;
	public static Decoder GetDecoder() => decoder;
	public static Decoder GetMimeDecoder() => mimeDecoder;
}
