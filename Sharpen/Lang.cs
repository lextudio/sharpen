using System.Linq;
using System.Runtime.CompilerServices;

namespace Sharpen;

public class RuntimeException : System.Exception {
	public RuntimeException() { }
	public RuntimeException(string message) : base(message) { }
	public RuntimeException(string message, System.Exception cause) : base(message, cause) { }
}
public class Error : System.Exception {
	public Error() { }
	public Error(string message) : base(message) { }
	public Error(string message, System.Exception cause) : base(message, cause) { }
}
public class AssertionError : Error { public AssertionError() { } public AssertionError(object message) : base(Strings.Of(message)) { } public AssertionError(string message, System.Exception cause) : base(message, cause) { } }
public class LinkageError : Error { public LinkageError(string message) : base(message) { } public LinkageError(string message, System.Exception cause) : base(message, cause) { } }
public class InternalError : Error { public InternalError(string message) : base(message) { } }
public class ServiceConfigurationError : Error { public ServiceConfigurationError(string message) : base(message) { } }
public class NoSuchElementException : RuntimeException { public NoSuchElementException() { } public NoSuchElementException(string message) : base(message) { } }
public class ConcurrentModificationException : RuntimeException { }
public class MissingResourceException(string message) : RuntimeException(message) { }
public class NumberFormatException(string message) : System.ArgumentException(message) { }
public class IllegalThreadStateException : System.ArgumentException { public IllegalThreadStateException() { } public IllegalThreadStateException(string message) : base(message) { } }
public class ClassNotFoundException(string message) : System.Exception(message) { }
public class NoSuchMethodException(string message) : System.Exception(message) { }
public class IllegalAccessException(string message) : System.Exception(message) { }
public class InstantiationException(string message) : System.Exception(message) { }
public class InvocationTargetException(string message, System.Exception cause) : System.Exception(message, cause) { public System.Exception GetTargetException() => InnerException; }

/// <summary>What Throwable has and an exception of .NET has not.</summary>
public static class Throwables {
	private sealed class More { internal System.Exception cause; internal System.Collections.Generic.List<System.Exception> suppressed = new(); }
	private static readonly ConditionalWeakTable<System.Exception, More> more = new();

	/// <summary>Whether Java would not make a method declare it.</summary>
	public static bool IsRuntime(this object e) => e is RuntimeException or System.ArgumentException or System.InvalidOperationException or System.NotSupportedException or System.NullReferenceException or System.IndexOutOfRangeException
		or System.InvalidCastException or System.ArithmeticException or System.ArrayTypeMismatchException or System.Security.SecurityException or System.FormatException;
	public static bool IsError(this object e) => e is Error or System.OutOfMemoryException or System.StackOverflowException or System.TypeInitializationException or System.TypeLoadException;
	/// <summary>The message of an exception that only has a cause.</summary>
	public static string TextOf(object cause) => cause switch { null => null, System.Exception e => ToText(e), _ => Strings.Of(cause) };
	public static string ToText(this System.Exception e) => e.GetType().FullName + (string.IsNullOrEmpty(e.Message) ? "" : ": " + e.Message);
	public static System.Exception GetCause(this System.Exception e) => e.InnerException ?? (more.TryGetValue(e, out More m) ? m.cause : null);
	public static System.Exception InitCause(this System.Exception e, System.Exception cause) {
		more.GetOrCreateValue(e).cause = cause;
		return e;
	}
	public static void AddSuppressed(this System.Exception e, System.Exception other) => more.GetOrCreateValue(e).suppressed.Add(other);
	public static System.Exception[] GetSuppressed(this System.Exception e) => more.TryGetValue(e, out More m) ? m.suppressed.ToArray() : System.Array.Empty<System.Exception>();
	public static void PrintStackTrace(this System.Exception e) => System.Console.Error.WriteLine(e);
	public static void PrintStackTrace(this System.Exception e, PrintStream to) => to.Println(e.ToString());
	public static void PrintStackTrace(this System.Exception e, PrintWriter to) => to.Println(e.ToString());
	public static System.Exception FillInStackTrace(this System.Exception e) => e;
}

public interface AutoCloseable : System.IDisposable {
	void Close();
	void System.IDisposable.Dispose() => Close();
}
public interface Closeable : AutoCloseable { }

public interface CharSequence {
	int Length();
	char CharAt(int index);
	CharSequence SubSequence(int from, int to);
	string ToString();
}

public sealed class StringChars(string text) : CharSequence {
	public int Length() => text.Length;
	public char CharAt(int index) => text[index];
	public CharSequence SubSequence(int from, int to) => new StringChars(text[from..to]);
	public override string ToString() => text;
	public override bool Equals(object o) => o is StringChars other && other.ToString() == text;
	public override int GetHashCode() => text.GetHashCode();
}

/// <summary>The methods of a Java string, which never look at the language of the user.</summary>
public static class Strings {
	private const System.StringComparison Exact = System.StringComparison.Ordinal;
	public static readonly Comparator<string> CASE_INSENSITIVE_ORDER = new ComparatorLambda<string>(CompareToIgnoreCase);

	public static CharSequence Chars(string s) => s == null ? null : new StringChars(s);
	/// <summary>What Java writes for a value.</summary>
	public static string Of(object o) => o switch {
		null => "null",
		string s => s,
		bool b => b ? "true" : "false",
		double d => OfDouble(d),
		float f => OfDouble(f),
		System.Exception e when e.GetType().GetMethod("ToString", System.Type.EmptyTypes).DeclaringType == typeof(System.Exception) => Throwables.ToText(e),
		System.Type t => "class " + t.FullName,
		System.IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
		_ => o.ToString()
	};
	private static string OfDouble(double d) => d.ToString(d == System.Math.Floor(d) && System.Math.Abs(d) < 1e7 ? "0.0" : "R", System.Globalization.CultureInfo.InvariantCulture);
	public static string ValueOf(object o) => Of(o);
	public static string ValueOf(char c) => c.ToString();
	public static string ValueOf(int i) => i.ToString(System.Globalization.CultureInfo.InvariantCulture);
	public static string ValueOf(long i) => i.ToString(System.Globalization.CultureInfo.InvariantCulture);
	public static string Join(string between, params string[] all) => string.Join(between, all.Select(Of));
	public static string Join<T>(string between, Iterable<T> all) => string.Join(between, all.Select(a => Of(a)));
	public static string Join(CharSequence between, params CharSequence[] all) => string.Join(between.ToString(), all.Select(a => a.ToString()));
	public static string Join<T>(CharSequence between, Iterable<T> all) => string.Join(between.ToString(), all.Select(a => Of(a)));
	/// <summary>An empty text that is no other's object: some use it as a mark.</summary>
#pragma warning disable CS0618
	public static string New() => string.Copy("");
#pragma warning restore CS0618
	public static string New(string s) => s;
	public static string New(char[] c) => new(c);
	public static string New(char[] c, int from, int count) => new(c, from, count);
	public static string New(byte[] b) => New(b, 0, b.Length, StandardCharsets.UTF_8);
	public static string New(byte[] b, Charset cs) => New(b, 0, b.Length, cs);
	public static string New(byte[] b, int from, int count) => New(b, from, count, StandardCharsets.UTF_8);
	public static string New(byte[] b, int from, int count, Charset cs) => cs.encoding.GetString(b, from, count);

	public static int CompareToOrdinal(this string s, string o) => string.CompareOrdinal(s, o);
	public static int CompareToIgnoreCase(this string s, string o) => string.Compare(s, o, System.StringComparison.OrdinalIgnoreCase);
	public static bool Contains(this string s, CharSequence part) => s.Contains(part.ToString(), Exact);
	public static bool StartsWithOrdinal(this string s, string part) => s.StartsWith(part, Exact);
	public static bool StartsWithOrdinal(this string s, string part, int from) => from >= 0 && from <= s.Length && System.MemoryExtensions.StartsWith(System.MemoryExtensions.AsSpan(s, from), part, Exact);
	public static bool EndsWithOrdinal(this string s, string part) => s.EndsWith(part, Exact);
	public static bool RegionMatches(this string s, bool ignoreCase, int at, string o, int from, int length) => at >= 0 && from >= 0 && at <= (long)s.Length - length && from <= (long)o.Length - length
		&& (length <= 0 || string.Compare(s, at, o, from, length, ignoreCase ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal) == 0);
	public static bool EqualsIgnoreCase(this string s, string o) => s.Equals(o, System.StringComparison.OrdinalIgnoreCase);
	public static byte[] GetBytes(this string s) => StandardCharsets.UTF_8.encoding.GetBytes(s);
	public static string New(byte[] b, int from, int count, string cs) => New(b, from, count, Charset.ForName(cs));
	public static string New(byte[] b, string cs) => New(b, Charset.ForName(cs));
	public static byte[] GetBytes(this string s, string cs) => GetBytes(s, Charset.ForName(cs));
	public static byte[] GetBytes(this string s, Charset cs) => cs.encoding.GetBytes(s);
	public static void GetChars(this string s, int from, int to, char[] into, int at) => s.CopyTo(from, into, at, to - from);
	public static int HashCode(this string s) {
		int hash = 0;
		foreach (char c in s) hash = 31 * hash + c;
		return hash;
	}
	public static int IndexOfOrdinal(this string s, string part) => s.IndexOf(part, Exact);
	public static int IndexOfOrdinal(this string s, string part, int from) => from >= s.Length ? part.Length == 0 ? s.Length : -1 : s.IndexOf(part, System.Math.Max(0, from), Exact);
	public static int IndexOfOrdinal(this string s, int c) => s.IndexOf((char)c);
	public static int IndexOfOrdinal(this string s, int c, int from) => from >= s.Length ? -1 : s.IndexOf((char)c, System.Math.Max(0, from));
	public static int LastIndexOfOrdinal(this string s, int c) => s.LastIndexOf((char)c);
	public static int LastIndexOfOrdinal(this string s, int c, int from) => from < 0 || s.Length == 0 ? -1 : s.LastIndexOf((char)c, System.Math.Min(from, s.Length - 1));
	public static int LastIndexOfOrdinal(this string s, string part) => s.LastIndexOf(part, Exact);
	public static bool IsBlank(this string s) => s.All(Character.IsWhitespace);
	public static bool IsEmpty(this string s) => s.Length == 0;
	public static bool Matches(this string s, string regex) => Pattern.Compile(regex).Matcher(Chars(s)).Matches();
	public static string Repeat(this string s, int n) => string.Concat(Enumerable.Repeat(s, n));
	public static string Replace(this string s, char a, char b) => s.Replace(a, b);
	public static string Replace(this string s, CharSequence a, CharSequence b) => a.Length() == 0 ? throw new System.NotSupportedException() : s.Replace(a.ToString(), b.ToString(), Exact);
	public static string ReplaceAll(this string s, string regex, string with) => Pattern.Compile(regex).Matcher(Chars(s)).ReplaceAll(with);
	public static string ReplaceFirst(this string s, string regex, string with) => Pattern.Compile(regex).Matcher(Chars(s)).ReplaceFirst(with);
	public static string[] SplitRegex(this string s, string regex) => SplitRegex(s, regex, 0);
	public static string[] SplitRegex(this string s, string regex, int limit) {
		System.Collections.Generic.List<string> all = new();
		int from = 0;
		foreach (System.Text.RegularExpressions.Match m in Pattern.Compile(regex).regex.Matches(s)) {
			if (limit > 0 && all.Count == limit - 1) break;
			if (m.Length == 0 && (m.Index == 0 || m.Index == s.Length) || m.Index + m.Length == 0) continue;
			all.Add(s[from..m.Index]);
			from = m.Index + m.Length;
		}
		if (all.Count == 0) return new[] { s };
		all.Add(s[from..]);
		if (limit == 0) while (all.Count > 0 && all[^1].Length == 0) all.RemoveAt(all.Count - 1);
		return all.ToArray();
	}
	public static string Strip(this string s) => StripTrailing(s.TrimStart(Spaces(s)));
	public static string StripTrailing(this string s) => s.TrimEnd(Spaces(s));
	private static char[] Spaces(string s) => s.Where(Character.IsWhitespace).Append(' ').Distinct().ToArray();
	public static string TrimAscii(this string s) {
		int from = 0, to = s.Length;
		while (from < to && s[from] <= ' ') from++;
		while (from < to && s[to - 1] <= ' ') to--;
		return s[from..to];
	}
	public static string Substring(this string s, int from) => s.Substring(from);
	public static string SubstringTo(this string s, int from, int to) => from < 0 || to > s.Length || from > to ? throw new System.IndexOutOfRangeException("begin " + from + ", end " + to + ", length " + s.Length) : s.Substring(from, to - from);
	public static CharSequence SubSequence(this string s, int from, int to) => Chars(SubstringTo(s, from, to));
	public static char[] ToCharArray(this string s) => s.ToCharArray();
	public static string ToLowerCase(this string s) => s.ToLowerInvariant();
	public static string ToLowerCase(this string s, Locale l) => s.ToLowerInvariant();
	public static string ToUpperCase(this string s) => s.ToUpperInvariant();
	public static string ToUpperCase(this string s, Locale l) => s.ToUpperInvariant();

	/// <summary>The formats of printf that are used: flags, width, precision and d, x, X, o, s, c, b, f, n, %.</summary>
	public static string Format(string format, params object[] all) {
		int next = 0;
		return System.Text.RegularExpressions.Regex.Replace(format, @"%(?:(\d+)\$)?([-#+ 0,(]*)(\d+)?(?:\.(\d+))?([a-zA-Z%])", m => {
			string flags = m.Groups[2].Value;
			char kind = m.Groups[5].Value[0];
			if (kind == 'n') return "\n";
			if (kind == '%') return "%";
			object value = all[m.Groups[1].Success ? int.Parse(m.Groups[1].Value) - 1 : next++];
			System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
			string text = value == null ? "null" : kind switch {
				'd' => System.Convert.ToInt64(value).ToString(flags.Contains(',') ? "N0" : "D", c),
				'x' => value switch { long l => l.ToString("x"), byte b => b.ToString("x2"), sbyte b => ((byte)b).ToString("x2"), _ => System.Convert.ToInt32(value).ToString("x") },
				'X' => value switch { long l => l.ToString("X"), byte b => b.ToString("X2"), sbyte b => ((byte)b).ToString("X2"), _ => System.Convert.ToInt32(value).ToString("X") },
				'o' => System.Convert.ToString(System.Convert.ToInt64(value), 8),
				'f' => System.Convert.ToDouble(value).ToString((flags.Contains(',') ? "N" : "F") + (m.Groups[4].Success ? m.Groups[4].Value : "6"), c),
				'c' when value is byte or sbyte or short or int => ((char)System.Convert.ToInt32(value)).ToString(),
				's' or 'S' or 'c' or 'b' => m.Groups[4].Success && Of(value) is var s && s.Length > int.Parse(m.Groups[4].Value) ? s[..int.Parse(m.Groups[4].Value)] : Of(value),
				_ => throw new System.ArgumentException("format %" + kind)
			};
			if (flags.Contains('+') && kind == 'd' && text[0] != '-') text = "+" + text;
			if (!m.Groups[3].Success) return text;
			int width = int.Parse(m.Groups[3].Value);
			if (flags.Contains('-')) return text.PadRight(width);
			if (!flags.Contains('0')) return text.PadLeft(width);
			return text[0] is '-' or '+' ? text[0] + text[1..].PadLeft(width - 1, '0') : text.PadLeft(width, '0');
		});
	}
}

public sealed class StringBuilder : CharSequence, Appendable {
	Appendable Appendable.Append(CharSequence s) => Append(s);
	Appendable Appendable.Append(char c) => Append(c);
	Appendable Appendable.Append(string s) => Append(s);
	private readonly System.Text.StringBuilder all;
	public StringBuilder() => all = new();
	public StringBuilder(int capacity) => all = new(capacity);
	public StringBuilder(string text) => all = new(text);
	public int Length() => all.Length;
	public char CharAt(int index) => all[index];
	public CharSequence SubSequence(int from, int to) => Strings.Chars(all.ToString(from, to - from));
	public string Substring(int from) => all.ToString(from, all.Length - from);
	public string Substring(int from, int to) => all.ToString(from, to - from);
	public void SetCharAt(int index, char c) => all[index] = c;
	public void SetLength(int length) => all.Length = length;
	public StringBuilder Append(string s) { all.Append(s ?? "null"); return this; }
	public StringBuilder Append(char c) { all.Append(c); return this; }
	public StringBuilder Append(int i) { all.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i}"); return this; }
	public StringBuilder Append(long i) { all.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i}"); return this; }
	public StringBuilder Append(bool b) => Append(b ? "true" : "false");
	public StringBuilder Append(object o) => Append(Strings.Of(o));
	public StringBuilder Append(CharSequence s) => Append(s?.ToString());
	public StringBuilder Append(CharSequence s, int from, int to) => Append(s.ToString()[from..to]);
	public StringBuilder Append(char[] c) { all.Append(c); return this; }
	public StringBuilder Append(char[] c, int from, int count) { all.Append(c, from, count); return this; }
	public StringBuilder Insert(int at, string s) { all.Insert(at, s); return this; }
	public StringBuilder Insert(int at, char c) { all.Insert(at, c); return this; }
	public StringBuilder Delete(int from, int to) { to = System.Math.Min(to, all.Length); all.Remove(from, to - from); return this; }
	public StringBuilder DeleteCharAt(int at) { all.Remove(at, 1); return this; }
	public StringBuilder Reverse() { char[] c = all.ToString().ToCharArray(); System.Array.Reverse(c); all.Clear().Append(c); return this; }
	public int IndexOf(string s) => all.ToString().IndexOf(s, System.StringComparison.Ordinal);
	public override string ToString() => all.ToString();
}

public sealed class StringJoiner(CharSequence between) {
	private readonly System.Collections.Generic.List<string> all = new();
	public StringJoiner Add(CharSequence s) { all.Add(s.ToString()); return this; }
	public override string ToString() => string.Join(between.ToString(), all);
}

public static class Integer {
	public const int MAX_VALUE = int.MaxValue, MIN_VALUE = int.MinValue, SIZE = 32, BYTES = 4;
	public static readonly System.Type TYPE = typeof(int);
	public static int HashCode(int i) => i;
	public static string ToString(int i, int radix) => Long.ToString(i, radix);
	public static int IntValue(this int? i) => i.Value;
	public static long LongValue(this int? i) => i.Value;
	public static int CompareTo(this int? a, int? b) => a.Value.CompareTo(b.Value);
	public static int BitCount(int i) => System.Numerics.BitOperations.PopCount((uint)i);
	public static int Compare(int a, int b) => a.CompareTo(b);
	public static int Max(int a, int b) => System.Math.Max(a, b);
	public static int Min(int a, int b) => System.Math.Min(a, b);
	public static int HighestOneBit(int i) => i == 0 ? 0 : (int)(0x80000000u >> NumberOfLeadingZeros(i));
	public static int LowestOneBit(int i) => i & -i;
	public static int NumberOfLeadingZeros(int i) => System.Numerics.BitOperations.LeadingZeroCount((uint)i);
	public static int NumberOfTrailingZeros(int i) => System.Numerics.BitOperations.TrailingZeroCount(i);
	public static int ParseInt(string s) => ParseInt(s, 10);
	public static int ParseInt(string s, int radix) {
		long value = Long.Parse(s, radix, true);
		return value is < int.MinValue or > int.MaxValue ? throw new NumberFormatException("For input string: \"" + s + "\"") : (int)value;
	}
	public static int ParseUnsignedInt(string s) => uint.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint v) ? (int)v : throw new NumberFormatException("For input string: \"" + s + "\"");
	public static int RemainderUnsigned(int a, int b) => (int)((uint)a % (uint)b);
	public static int RotateLeft(int i, int n) => (int)System.Numerics.BitOperations.RotateLeft((uint)i, n);
	public static int RotateRight(int i, int n) => (int)System.Numerics.BitOperations.RotateRight((uint)i, n);
	public static int Signum(int i) => System.Math.Sign(i);
	public static string ToHexString(int i) => i.ToString("x");
	public static string ToOctalString(int i) => System.Convert.ToString(i, 8);
	public static string ToString(int i) => Strings.ValueOf(i);
	public static string ToText(int i) => Strings.ValueOf(i);
	public static string ToText(this int? i) => Strings.ValueOf(i.Value);
	public static int? ValueOf(int i) => i;
	public static int? ValueOf(string s) => ParseInt(s);
}
public static class Long {
	public const long MAX_VALUE = long.MaxValue, MIN_VALUE = long.MinValue;
	public const int BYTES = 8, SIZE = 64;
	public static readonly System.Type TYPE = typeof(long);
	public static int CompareUnsigned(long a, long b) => ((ulong)a).CompareTo((ulong)b);
	public static long? ValueOf(string s) => ParseLong(s);
	public static string ToString(long i, int radix) {
		if (i == 0) return "0";
		System.Text.StringBuilder all = new();
		for (System.Int128 left = System.Int128.Abs(i); left > 0; left /= radix) all.Insert(0, "0123456789abcdefghijklmnopqrstuvwxyz"[(int)(left % radix)]);
		return (i < 0 ? "-" : "") + all;
	}
	public static int HashCode(long l) => (int)(l ^ l >>> 32);
	internal static long Parse(string s, int radix, bool sign) {
		System.Numerics.BigInteger value = 0;
		int i = s is { Length: > 1 } && (s[0] == '-' && sign || s[0] == '+') ? 1 : 0;
		if (string.IsNullOrEmpty(s)) throw new NumberFormatException("For input string: \"" + s + "\"");
		for (int at = i; at < s.Length; at++) {
			int digit = Character.Digit(s[at], radix);
			if (digit < 0) throw new NumberFormatException("For input string: \"" + s + "\"");
			value = value * radix + digit;
		}
		if (i == 1 && s[0] == '-') value = -value;
		if (value < long.MinValue || value > (sign ? long.MaxValue : ulong.MaxValue)) throw new NumberFormatException("For input string: \"" + s + "\"");
		return sign ? (long)value : (long)(ulong)value;
	}
	public static long LongValue(this long? i) => i.Value;
	public static int IntValue(this long? i) => (int)i.Value;
	public static int CompareTo(this long? a, long? b) => a.Value.CompareTo(b.Value);
	public static int Compare(long a, long b) => a.CompareTo(b);
	public static int NumberOfLeadingZeros(long i) => System.Numerics.BitOperations.LeadingZeroCount((ulong)i);
	public static int NumberOfTrailingZeros(long i) => System.Numerics.BitOperations.TrailingZeroCount(i);
	public static int BitCount(long i) => System.Numerics.BitOperations.PopCount((ulong)i);
	public static long ParseLong(string s) => Parse(s, 10, true);
	public static long ParseUnsignedLong(string s) => Parse(s, 10, false);
	public static int Signum(long i) => System.Math.Sign(i);
	public static string ToHexString(long i) => i.ToString("x");
	public static string ToString(long i) => Strings.ValueOf(i);
	public static string ToText(long i) => Strings.ValueOf(i);
	public static string ToText(this long? i) => Strings.ValueOf(i.Value);
	public static long? ValueOf(long i) => i;
}
public static class Short { public const short MAX_VALUE = short.MaxValue, MIN_VALUE = short.MinValue; public const int BYTES = 2, SIZE = 16; public static readonly System.Type TYPE = typeof(short); }
public static class Byte {
	public const int BYTES = 1, SIZE = 8;
	/// <summary>Of the signed byte of Java.</summary>
	public const byte MAX_VALUE = 127, MIN_VALUE = 128;
	public static readonly System.Type TYPE = typeof(byte);
	public static int CompareUnsigned(byte a, byte b) => a - b;
	public static byte? ValueOf(byte b) => b;
}
public static class Float { public static readonly System.Type TYPE = typeof(float); public static float? ValueOf(float f) => f; }
public static class Double {
	public const double NaN = double.NaN;
	public static readonly System.Type TYPE = typeof(double);
	public static bool IsNaN(double d) => double.IsNaN(d);
	public static double ParseDouble(string s) => double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : throw new NumberFormatException("For input string: \"" + s + "\"");
	public static double? ValueOf(double d) => d;
	public static long LongValue(this double? d) => (long)d.Value;
	public static double DoubleValue(this double? d) => d.Value;
}
public static class Number {
	public static int IntValue(object n) => System.Convert.ToInt32(n);
	public static long LongValue(object n) => System.Convert.ToInt64(n);
}
public static class Boolean {
	public static readonly bool? TRUE = true, FALSE = false;
	public static bool BooleanValue(this bool? b) => b.Value;
	public static bool GetBoolean(string name) => ParseBoolean(JavaSystem.GetProperty(name));
	public static int HashCode(bool b) => b ? 1231 : 1237;
	public static bool ParseBoolean(string s) => "true".Equals(s, System.StringComparison.OrdinalIgnoreCase);
	public static string ToString(bool b) => b ? "true" : "false";
	public static string ToText(bool b) => b ? "true" : "false";
	public static string ToText(this bool? b) => b.Value ? "true" : "false";
	public static bool? ValueOf(string s) => ParseBoolean(s);
	public static bool? ValueOf(bool b) => b;
}
public static class Character {
	public static int Compare(char a, char b) => a - b;
	public static string ToString(char c) => c.ToString();
	public static char CharValue(this char? c) => c.Value;
	public static int Digit(char c, int radix) {
		int d = c switch { >= '0' and <= '9' => c - '0', >= 'a' and <= 'z' => c - 'a' + 10, >= 'A' and <= 'Z' => c - 'A' + 10, _ => -1 };
		return d < radix ? d : -1;
	}
	public static bool IsAlphabetic(int c) => char.IsLetter((char)c);
	public static bool IsDigit(char c) => char.IsDigit(c);
	public static bool IsHighSurrogate(char c) => char.IsHighSurrogate(c);
	public static bool IsISOControl(char c) => c <= 0x1f || c is >= '\x7f' and <= '\x9f';
	public static bool IsLetter(char c) => char.IsLetter(c);
	public static bool IsLetterOrDigit(char c) => char.IsLetterOrDigit(c);
	public static bool IsLowerCase(char c) => char.IsLower(c);
	public static bool IsUpperCase(char c) => char.IsUpper(c);
	/// <summary>In Java the spaces that do not break are none, and the four separators of ASCII are.</summary>
	public static bool IsSpaceChar(char c) => char.IsSeparator(c);
	public static bool IsWhitespace(char c) => c is >= '\t' and <= '\r' or >= '\x1c' and <= '\x1f' || char.IsWhiteSpace(c) && c is not ('\u00a0' or '\u2007' or '\u202f' or '\u0085');
	public static bool IsWhitespace(int c) => IsWhitespace((char)c);
	public static char ToTitleCase(char c) => char.ToUpperInvariant(c);
	public static char ToUpperCase(char c) => char.ToUpperInvariant(c);
	public static char ToLowerCase(char c) => char.ToLowerInvariant(c);
	public static char? ValueOf(char c) => c;
}

public static class JavaMath {
	public static int Abs(int a) => a == int.MinValue ? a : System.Math.Abs(a);
	public static long Abs(long a) => a == long.MinValue ? a : System.Math.Abs(a);
	public static int AddExact(int a, int b) => checked(a + b);
	public static double Ceil(double a) => System.Math.Ceiling(a);
	public static int FloorDiv(int a, int b) => (int)System.Math.Floor((double)a / b);
	public static double Log(double a) => System.Math.Log(a);
	public static double Sqrt(double a) => System.Math.Sqrt(a);
	public static double Pow(double a, double b) => System.Math.Pow(a, b);
	public static double Max(double a, double b) => System.Math.Max(a, b);
	public static int Max(int a, int b) => System.Math.Max(a, b);
	public static long Max(long a, long b) => System.Math.Max(a, b);
	public static double Min(double a, double b) => System.Math.Min(a, b);
	public static int Min(int a, int b) => System.Math.Min(a, b);
	public static long Min(long a, long b) => System.Math.Min(a, b);
	public static int MultiplyExact(int a, int b) => checked(a * b);
	public static long MultiplyExact(long a, long b) => checked(a * b);
	public static int Round(float a) => (int)System.Math.Floor(a + 0.5f);
	public static long Round(double a) => (long)System.Math.Floor(a + 0.5);
	public static int ToIntExact(long a) => checked((int)a);
}

public static class JavaSystem {
	public static readonly PrintStream @out = new(new NetOutputStream(System.Console.OpenStandardOutput())), err = new(new NetOutputStream(System.Console.OpenStandardError()));
	private static readonly long start = System.Diagnostics.Stopwatch.GetTimestamp();
	public static void Arraycopy(System.Array from, int a, System.Array to, int b, int count) => System.Array.Copy(from, a, to, b, count);
	public static long CurrentTimeMillis() => System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	public static long NanoTime() => (long)(System.Diagnostics.Stopwatch.GetElapsedTime(start).Ticks * 100);
	public static void Exit(int code) => System.Environment.Exit(code);
	public static void Gc() => System.GC.Collect();
	public static void RunFinalization() => System.GC.WaitForPendingFinalizers();
	public static int IdentityHashCode(object o) => RuntimeHelpers.GetHashCode(o);
	public static string Getenv(string name) => System.Environment.GetEnvironmentVariable(name);
	internal static readonly System.Collections.Generic.Dictionary<string, string> properties = new();
	public static Properties GetProperties() {
		Properties all = new();
		foreach (string name in new[] { "os.name", "user.home", "user.name", "user.dir", "java.io.tmpdir", "java.version", "java.vendor", "file.separator", "path.separator", "line.separator" }) if (GetProperty(name) is { } value) all.SetProperty(name, value);
		foreach (var (name, value) in properties) all.SetProperty(name, value);
		return all;
	}
	public static string GetProperty(string name) => properties.TryGetValue(name, out string set) ? set : name switch {
		"os.name" => System.OperatingSystem.IsWindows() ? "Windows" : System.OperatingSystem.IsLinux() || System.OperatingSystem.IsAndroid() ? "Linux" : "Mac OS X",
		"user.home" => System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
		"user.name" => System.Environment.UserName,
		"user.dir" => System.Environment.CurrentDirectory,
		"java.io.tmpdir" => System.IO.Path.GetTempPath(),
		"java.version" => System.Environment.Version.ToString(),
		"java.vendor" => ".NET",
		"file.encoding" or "native.encoding" or "sun.jnu.encoding" => "UTF-8",
		"line.separator" => System.Environment.NewLine,
		_ => null
	};
	public static string LineSeparator() => System.Environment.NewLine;
	public static string GetProperty(string name, string other) => GetProperty(name) ?? other;
}

/// <summary>An enumeration of Java is a class with a fixed set of objects.</summary>
public abstract class Enum : AnyComparable {
	private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Type, System.Collections.Generic.List<Enum>> all = new();
	private string name;
	private int ordinal;
	internal static System.Type Declaring(System.Type type) {
		while (type.BaseType != typeof(Enum)) type = type.BaseType;
		return type;
	}
	public Enum Init(string name, int ordinal) {
		(this.name, this.ordinal) = (name, ordinal);
		all.GetOrAdd(Declaring(GetType()), _ => new()).Add(this);
		return this;
	}
	internal static Enum[] All(System.Type type) {
		RuntimeHelpers.RunClassConstructor(type.TypeHandle);
		return all.TryGetValue(type, out var found) ? found.ToArray() : System.Array.Empty<Enum>();
	}
	public static Enum ValueOf(System.Type type, string name) => All(type).FirstOrDefault(e => e.name == name) ?? throw new System.ArgumentException("No enum constant " + type.FullName + "." + name);
	public static T ValueOf<T>(System.Type type, string name) => (T)(object)ValueOf(type, name);
	public string Name() => name;
	public int Ordinal() => ordinal;
	public int CompareTo(Enum other) => ordinal - other.ordinal;
	int AnyComparable.CompareToAny(object other) => CompareTo((Enum)other);
	public System.Type GetDeclaringClass() => Declaring(GetType());
	public override string ToString() => name;
}

public sealed class Constructor(System.Reflection.ConstructorInfo of) {
	public object NewInstance(params object[] all) {
		try {
			return of.Invoke(all);
		} catch (System.Reflection.TargetInvocationException e) {
			throw new InvocationTargetException(e.InnerException.Message, e.InnerException);
		}
	}
}
public sealed class Constructor<T>(System.Reflection.ConstructorInfo of) {
	public T NewInstance(params object[] all) => (T)new Constructor(of).NewInstance(all);
}
public sealed class Method(System.Reflection.MethodInfo of) {
	public void SetAccessible(bool on) { }
	public object Invoke(object on, params object[] all) {
		try {
			return of.Invoke(on, all);
		} catch (System.Reflection.TargetInvocationException e) {
			throw new InvocationTargetException(e.InnerException.Message, e.InnerException);
		}
	}
}
public static class Modifier {
	public const int PUBLIC = 1, STATIC = 8, FINAL = 16;
	public static bool IsPublic(int m) => (m & PUBLIC) != 0;
	public static bool IsStatic(int m) => (m & STATIC) != 0;
	public static bool IsFinal(int m) => (m & FINAL) != 0;
}
/// <summary>How Java calls a field or an interface that C# calls otherwise.</summary>
[System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Interface)]
public sealed class JavaNameAttribute(string name) : System.Attribute {
	public string Name => name;
}
public sealed class Field(System.Reflection.FieldInfo of) {
	internal static string NameOf(System.Reflection.FieldInfo of) => ((JavaNameAttribute)System.Attribute.GetCustomAttribute(of, typeof(JavaNameAttribute)))?.Name ?? of.Name;
	public string GetName() => NameOf(of);
	public void SetAccessible(bool on) { }
	public int GetModifiers() => (of.IsStatic ? Modifier.STATIC : 0) | (of.IsPublic ? Modifier.PUBLIC : 0) | (of.IsInitOnly || of.IsLiteral ? Modifier.FINAL : 0);
	public byte GetByte(object on) => (byte)Get(on);
	public new System.Type GetType() => of.FieldType;
	public object Get(object on) => of.GetValue(on);
	public void Set(object on, object value) => of.SetValue(on, value);
}
public sealed class Package(System.Type of) {
	public string GetImplementationVersion() => of.Assembly.GetName().Version?.ToString();
	public string GetName() => of.Namespace;
}
/// <summary>Reads what Java has on its class path: files embedded into the assembly under their name in Java, compared without regard to case because the namespaces of C# begin with capitals.</summary>
public class ClassLoader(System.Reflection.Assembly of = null) {
	/// <summary>Where files are looked for that no assembly has.</summary>
	public static string Folder;
	/// <summary>How the namespaces of C# are called in Java.</summary>
	public static readonly System.Collections.Generic.Dictionary<string, string> Roots = new() { ["NGit/"] = "org/eclipse/jgit/", ["SshdSharp/"] = "org/apache/sshd/" };
	private static readonly ClassLoader system = new(typeof(ClassLoader).Assembly);
	public static ClassLoader GetSystemClassLoader() => system;
	/// <summary>Classes are not found by their name, which would keep the trimmer from its work.</summary>
	public System.Type LoadClass(string name) => throw new ClassNotFoundException(name);
	private static string InJava(string name) {
		foreach (var (net, java) in Roots) if (name.StartsWith(net, System.StringComparison.Ordinal)) return java + name[net.Length..];
		return name;
	}
	private static File Find(string name) => Folder != null && System.IO.Path.Combine(Folder, InJava(name)) is var f && System.IO.File.Exists(f) ? new(f) : null;
	private System.Func<System.IO.Stream> Embedded(string name) => of?.GetManifestResourceNames().FirstOrDefault(n => n.Equals(InJava(name), System.StringComparison.OrdinalIgnoreCase)) is { } found ? () => of.GetManifestResourceStream(found) : null;
	public Enumeration<URL> GetResources(string name) => Collections.EmptyEnumeration<URL>();
	public URL GetResource(string name) => Find(name)?.ToURI().ToURL() ?? (Embedded(name) is { } open ? new URL("jar:embedded:/" + InJava(name), open) : null);
	public InputStream GetResourceAsStream(string name) => Find(name) is { } f ? new FileInputStream(f) : Embedded(name) is { } open ? new NetInputStream(open()) : null;
}

public static class Classes {
	private const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
	private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.Assembly, ClassLoader> loaders = new();
	public static string GetName(this System.Type t) => t.IsDefined(typeof(JavaNameAttribute), false) ? (t.IsNested ? GetName(t.DeclaringType) + "+" : t.Namespace + ".") + GetSimpleName(t) : t.FullName;
	public static string GetCanonicalName(this System.Type t) => t.FullName.Replace('+', '.');
	public static string GetSimpleName(this System.Type t) => ((JavaNameAttribute)System.Attribute.GetCustomAttribute(t, typeof(JavaNameAttribute), false))?.Name ?? t.Name.Split('`')[0];
	public static string ToText(this System.Type t) => "class " + t.FullName;
	public static bool IsInstance(this System.Type t, object o) => t.IsInstanceOfType(o);
	public static bool IsAssignableFrom(this System.Type t, System.Type other) => t.IsAssignableFrom(other);
	public static object Cast(this System.Type t, object o) => o == null || t.IsInstanceOfType(o) ? o : throw new System.InvalidCastException("Cannot cast " + o.GetType() + " to " + t);
	public static ClassLoader GetClassLoader(this System.Type t) => loaders.GetOrAdd(t.Assembly, a => new(a));
	public static InputStream GetResourceAsStream(this System.Type t, string name) => t.GetClassLoader().GetResourceAsStream(name[0] == '/' ? name[1..] : t.Namespace.Replace('.', '/') + "/" + name);
	public static URL GetResource(this System.Type t, string name) => t.GetClassLoader().GetResource(name[0] == '/' ? name[1..] : t.Namespace.Replace('.', '/') + "/" + name);
	public static Field GetDeclaredField(this System.Type t, string name) =>
		(t.GetFields(Any).FirstOrDefault(f => Field.NameOf(f) == name) ?? t.GetField(name, Any)) is { } f ? new Field(f) : throw new System.MissingFieldException(t.FullName, name);
	public static Method GetDeclaredMethod(this System.Type t, string name, params System.Type[] types) => GetMethod(t, name, types);
	public static Package GetPackage(this System.Type t) => new(t);
	public static Field[] GetFields(this System.Type t) => t.GetFields().Select(f => new Field(f)).ToArray();
	public static Field[] GetDeclaredFields(this System.Type t) => t.GetFields(Any | System.Reflection.BindingFlags.DeclaredOnly).Select(f => new Field(f)).ToArray();
	public static Method GetMethod(this System.Type t, string name, params System.Type[] types) {
		for (System.Type at = t; at != null; at = at.BaseType) if (at.GetMethod(char.ToUpperInvariant(name[0]) + name[1..], Any, types) is { } m) return new Method(m);
		throw new NoSuchMethodException(t.FullName + "." + name);
	}
	public static Constructor GetConstructor(this System.Type t, params System.Type[] types) => t.GetConstructor(types) is { } c ? new Constructor(c) : throw new NoSuchMethodException(t.FullName);
	public static Constructor GetDeclaredConstructor(this System.Type t, params System.Type[] types) => t.GetConstructor(Any, types) is { } c ? new Constructor(c) : throw new NoSuchMethodException(t.FullName);
	public static System.Type ForName(string name) => typeof(Classes).Assembly.GetType(name) ?? throw new ClassNotFoundException(name);
	public static System.Type ForName(string name, bool init, ClassLoader loader) => ForName(name);
}

public static class ServiceLoader {
	public static ServiceLoader<S> Load<S>(System.Type type) => new();
	public static ServiceLoader<S> Load<S>(System.Type type, ClassLoader from) => new();
}
/// <summary>Finds nothing: what can be exchanged is set by the program.</summary>
public sealed class ServiceLoader<S> : Iterable<S> { public Iterator<S> Iterator() => new EnumeratorIterator<S>(System.Array.Empty<S>()); }

public abstract class Reference<T> {
	private protected System.WeakReference<object> weak;
	private protected object strong;
	private readonly ReferenceQueue<T> queue;
	private int queued;
	private protected Reference(T value, ReferenceQueue<T> queue) => this.queue = queue;
	public virtual T Get() => (T)(strong ?? (weak != null && weak.TryGetTarget(out object t) ? t : null));
	public virtual void Clear() => (strong, weak) = (null, null);
	public virtual bool Enqueue() {
		if (queue == null || System.Threading.Interlocked.Exchange(ref queued, 1) != 0) return false;
		queue.all.Enqueue(this);
		return true;
	}
}
public class WeakReference<T> : Reference<T> {
	public WeakReference(T value) : base(value, null) => weak = new(value);
	public WeakReference(T value, ReferenceQueue<T> queue) : base(value, queue) => weak = new(value);
}
/// <summary>Holds what it refers to until the memory of the process gets short; then only as long as somebody else holds it.</summary>
public class SoftReference<T> : Reference<T> {
	private static readonly System.Collections.Concurrent.ConcurrentQueue<System.WeakReference<SoftReference<T>>> all = new();
	private sealed class Watch {
		~Watch() {
			System.GCMemoryInfo info = System.GC.GetGCMemoryInfo();
			if (info.MemoryLoadBytes >= info.HighMemoryLoadThresholdBytes * 0.95) for (int n = all.Count; n > 0 && all.TryDequeue(out var one); n--) if (one.TryGetTarget(out SoftReference<T> r)) r.strong = null;
			for (int n = all.Count; n > 0 && all.TryDequeue(out var one); n--) if (one.TryGetTarget(out SoftReference<T> r) && r.strong != null) all.Enqueue(one);
			if (!System.Environment.HasShutdownStarted) System.GC.ReRegisterForFinalize(this);
		}
	}
	static SoftReference() => new Watch();
	public SoftReference(T value) : this(value, null) { }
	public SoftReference(T value, ReferenceQueue<T> queue) : base(value, queue) {
		(weak, strong) = (new(value), value);
		all.Enqueue(new(this));
	}
}
public class ReferenceQueue<T> {
	internal readonly System.Collections.Concurrent.ConcurrentQueue<Reference<T>> all = new();
	public Reference<T> Poll() => all.TryDequeue(out Reference<T> r) ? r : null;
}

public class BigInteger : Comparable<BigInteger> {
	private readonly System.Numerics.BigInteger value;
	public static readonly BigInteger ZERO = new(0), ONE = new(1), TWO = new(2);
	internal BigInteger(System.Numerics.BigInteger value) => this.value = value;
	private BigInteger(int value) => this.value = value;
	public BigInteger(byte[] b) => value = b.Length == 0 ? throw new NumberFormatException("Zero length BigInteger") : new(b, false, true);
	public BigInteger(int sign, byte[] b) => value = new System.Numerics.BigInteger(b, true, true) * sign;
	public BigInteger(string text, int radix) {
		foreach (char c in text) value = value * radix + (Character.Digit(c, radix) is >= 0 and var d ? d : throw new NumberFormatException("For input string: \"" + text + "\""));
	}
	public static BigInteger ValueOf(long n) => new(new System.Numerics.BigInteger(n));
	public virtual byte[] ToByteArray() => value.ToByteArray(false, true);
	public virtual int BitLength() => (int)(value.Sign < 0 ? (-value - 1).GetBitLength() : value.GetBitLength()) is var n && value.IsZero ? 0 : n;
	public virtual int Signum() => value.Sign;
	public virtual int IntValue() => (int)(uint)(value & uint.MaxValue);
	public virtual long LongValue() => (long)(ulong)(value & ulong.MaxValue);
	public virtual BigInteger Add(BigInteger o) => new(value + o.value);
	public virtual BigInteger Subtract(BigInteger o) => new(value - o.value);
	public virtual BigInteger Multiply(BigInteger o) => new(value * o.value);
	public virtual BigInteger Remainder(BigInteger o) => new(value % o.value);
	public virtual BigInteger Mod(BigInteger o) => new(value % o.value is var r && r.Sign < 0 ? r + o.value : r);
	public virtual BigInteger ModPow(BigInteger e, BigInteger m) => new(System.Numerics.BigInteger.ModPow(value, e.value, m.value) is var r && r.Sign < 0 ? r + m.value : r);
	public virtual BigInteger SetBit(int n) => new(value | System.Numerics.BigInteger.One << n);
	public virtual bool TestBit(int n) => !(value >> n).IsEven;
	public virtual int CompareTo(BigInteger o) => value.CompareTo(o.value);
	public override bool Equals(object o) => o is BigInteger b && b.value == value;
	public override int GetHashCode() => value.GetHashCode();
	public override string ToString() => value.ToString();
}

/// <summary>Gives the numbers that Java gives for the same seed.</summary>
public class Random(long seed) {
	private long seed = (seed ^ 0x5DEECE66DL) & (1L << 48) - 1;
	public Random() : this(System.Random.Shared.NextInt64()) { }
	protected virtual int Next(int bits) {
		lock (this) seed = seed * 0x5DEECE66DL + 0xBL & (1L << 48) - 1;
		return (int)(seed >>> 48 - bits);
	}
	public virtual int NextInt() => Next(32);
	public virtual int NextInt(int limit) {
		if ((limit & -limit) == limit) return (int)(limit * (long)Next(31) >> 31);
		for (;;) if (Next(31) is var bits && unchecked(bits - bits % limit + (limit - 1)) >= 0) return bits % limit;
	}
	public virtual long NextLong() => ((long)Next(32) << 32) + Next(32);
	public virtual bool NextBoolean() => Next(1) != 0;
	public virtual void NextBytes(byte[] into) {
		for (int i = 0, n = 0; i < into.Length; i++, n >>= 8) {
			if (i % 4 == 0) n = NextInt();
			into[i] = (byte)n;
		}
	}
}
public class SecureRandom : Random {
	protected override int Next(int bits) => (int)(System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue) * 2L + System.Security.Cryptography.RandomNumberGenerator.GetInt32(2) >> 32 - bits);
	public override void NextBytes(byte[] into) => System.Security.Cryptography.RandomNumberGenerator.Fill(into);
}
public sealed class UUID(long most, long least) {
	public static UUID RandomUUID() {
		byte[] b = System.Guid.NewGuid().ToByteArray(true);
		return new(System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(b), System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(System.MemoryExtensions.AsSpan(b, 8)));
	}
	public long GetMostSignificantBits() => most;
	public long GetLeastSignificantBits() => least;
	public override string ToString() => most.ToString("x16").Insert(12, "-").Insert(8, "-") + "-" + least.ToString("x16").Insert(4, "-");
}
