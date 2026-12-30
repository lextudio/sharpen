using System.Globalization;
using System.Linq;
using Regex = System.Text.RegularExpressions;

namespace Sharpen;

public sealed class Locale(string language, string country, string variant) {
	public static readonly Locale ROOT = new("", "", ""), US = new("en", "US", ""), ENGLISH = new("en", "", "");
	private static Locale given;
	public static Locale GetDefault() => given ?? (CultureInfo.CurrentCulture.Name.Split('-') is var p && p.Length > 1 ? new(p[0], p[^1], "") : new(p[0], "", ""));
	public static void SetDefault(Locale l) => given = l;
	internal CultureInfo Culture => language.Length == 0 ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(country.Length == 0 ? language : language + "-" + country);
	private string Name => string.Join("_", new[] { language, country, variant }.Where(s => s.Length > 0));
	public override bool Equals(object o) => o is Locale l && l.Name == Name;
	public override int GetHashCode() => Name.GetHashCode();
	public override string ToString() => Name;
}

/// <summary>The texts of JGit are resources with the name of their class.</summary>
public sealed class ResourceBundle(Map<string, string> all, Locale locale) {
	public static ResourceBundle GetBundle(string name, Locale locale, ClassLoader loader) {
		string plain = name[(name.LastIndexOfAny(new[] { '.', '+' }) + 1)..], place = locale.ToString();
		if (place.Length > 0 && Find(plain + "_" + place, locale) is { } own) return own;
		if (place.IndexOf('_') is var at && at > 0 && Find(plain + "_" + place[..at], new(place[..at], "", "")) is { } language) return language;
		return Find(plain, Locale.ROOT) ?? throw new MissingResourceException("Can't find bundle for base name " + name + ", locale " + locale);
	}
	private static ResourceBundle Find(string file, Locale of) {
		foreach (System.Reflection.Assembly a in new[] { typeof(ResourceBundle).Assembly }.Concat(System.AppDomain.CurrentDomain.GetAssemblies()).Where(a => !a.IsDynamic))
			if (a.GetManifestResourceNames().FirstOrDefault(n => n == file + ".properties" || n.EndsWith("." + file + ".properties", System.StringComparison.Ordinal)) is { } found) {
				using System.IO.StreamReader r = new(a.GetManifestResourceStream(found), System.Text.Encoding.UTF8);
				return new(Read(r), of);
			}
		return null;
	}
	private static Map<string, string> Read(System.IO.TextReader from) {
		HashMap<string, string> all = new();
		while (from.ReadLine() is { } line) {
			line = line.TrimStart();
			if (line.Length == 0 || line[0] is '#' or '!') continue;
			while (line.Reverse().TakeWhile(c => c == '\\').Count() % 2 == 1) line = line[..^1] + (from.ReadLine() ?? "").TrimStart();
			int at = 0;
			while (at < line.Length && line[at] is not ('=' or ':' or ' ' or '\t')) at += line[at] == '\\' ? 2 : 1;
			at = System.Math.Min(at, line.Length);
			string value = line[at..].TrimStart();
			if (value.Length > 0 && value[0] is '=' or ':') value = value[1..].TrimStart();
			all.Put(Plain(line[..at]), Plain(value));
		}
		return all;
	}
	private static string Plain(string s) => Regex.Regex.Replace(s, @"\\(u[0-9a-fA-F]{4}|.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", "r" => "\r", "f" => "\f", ['u', _, _, _, _] u => ((char)System.Convert.ToInt32(u[1..], 16)).ToString(), var c => c });
	public string GetString(string key) => all.Get(key) ?? throw new MissingResourceException("Can't find resource for key " + key);
	public Locale GetLocale() => locale;
}

public static class MessageFormat {
	public static string Format(string pattern, params object[] all) {
		System.Text.StringBuilder text = new();
		bool quoted = false;
		for (int i = 0; i < pattern.Length; i++) {
			char c = pattern[i];
			if (c == '\'') {
				if (i + 1 < pattern.Length && pattern[i + 1] == '\'') {
					text.Append('\'');
					i++;
				} else quoted = !quoted;
			} else if (c == '{' && !quoted && pattern.IndexOf('}', i) is var end && end > 0) {
				string[] part = pattern[(i + 1)..end].Split(',', 3);
				int n = int.Parse(part[0], CultureInfo.InvariantCulture);
				object value = all != null && n < all.Length ? all[n] : null;
				text.Append(all == null || n >= all.Length ? "{" + n + "}" : value switch {
					sbyte or byte or short or int or long => System.Convert.ToInt64(value).ToString(part.Length > 2 && part[2].Trim() is "#" or "0" ? "D" : "N0", CultureInfo.InvariantCulture),
					float or double => System.Convert.ToDouble(value).ToString("#,##0.###", CultureInfo.InvariantCulture),
					_ => Strings.Of(value)
				});
				i = end;
			} else text.Append(c);
		}
		return text.ToString();
	}
}
public static class Normalizer {
	public sealed class Form(System.Text.NormalizationForm of) { internal readonly System.Text.NormalizationForm of = of; public static readonly Form NFC = new(System.Text.NormalizationForm.FormC), NFD = new(System.Text.NormalizationForm.FormD); }
	public static string Normalize(CharSequence s, Form f) => s.ToString().Normalize(f.of);
	public static bool IsNormalized(CharSequence s, Form f) => s.ToString().IsNormalized(f.of);
}

public class PatternSyntaxException(string message, string pattern) : System.ArgumentException(message + " near " + pattern) { }
public sealed class Pattern {
	public const int CASE_INSENSITIVE = 2, MULTILINE = 8, DOTALL = 32;
	internal readonly Regex.Regex regex, whole;
	private readonly string text;
	private Pattern(string text, int flags) {
		this.text = text;
		string net = ToNet(text, (flags & DOTALL) != 0 || text.Contains("(?s"));
		Regex.RegexOptions options = Regex.RegexOptions.CultureInvariant | ((flags & CASE_INSENSITIVE) != 0 ? Regex.RegexOptions.IgnoreCase : 0) | ((flags & MULTILINE) != 0 ? Regex.RegexOptions.Multiline : 0) | ((flags & DOTALL) != 0 ? Regex.RegexOptions.Singleline : 0);
		try {
			regex = new(net, options);
			whole = new(@"\G(?:" + net + @")\z", options);
		} catch (System.ArgumentException e) {
			throw new PatternSyntaxException(e.Message, text);
		}
	}
	private static string Set(string name) => name switch {
		"h" => @" \t\u00A0\u1680\u180e\u2000-\u200a\u202f\u205f\u3000", "v" => @"\n\x0B\f\r\u0085\u2028\u2029", "d" or "Digit" => "0-9", "w" => "a-zA-Z0-9_", "s" or "Space" => @" \t\n\x0B\f\r",
		"Alnum" => "a-zA-Z0-9", "Alpha" => "a-zA-Z", "Blank" => @" \t", "Cntrl" => @"\x00-\x1F\x7F", "Graph" => "!-~", "Print" => " -~", "Punct" => @"!-/:-@\[-`{-~", "XDigit" => "0-9a-fA-F", "Lower" => "a-z", "Upper" => "A-Z",
		"javaWhitespace" => @"\s", "javaDigit" => @"\p{Nd}", "javaLetter" => @"\p{L}", _ => null
	};
	/// <summary>The language is nearly the same, but the letters for sets mean ASCII in Java, and \h, \v, \Q and "possessive" are not in .NET.</summary>
	private static string ToNet(string text, bool all) {
		System.Text.StringBuilder net = new();
		bool inSet = false;
		int nested = 0;
		for (int i = 0; i < text.Length; i++) {
			char c = text[i];
			if (c == '\\' && i + 1 < text.Length) {
				char next = text[++i];
				if (next == 'Q') {
					int end = text.IndexOf("\\E", i, System.StringComparison.Ordinal);
					net.Append(Regex.Regex.Escape(text[(i + 1)..(end < 0 ? text.Length : end)]).Replace("]", "\\]"));
					i = end < 0 ? text.Length : end + 1;
					continue;
				}
				string name = next.ToString(), whole = "\\" + next;
				if ((next is 'p' or 'P') && i + 1 < text.Length && text[i + 1] == '{') {
					int end = text.IndexOf('}', i);
					name = text[(i + 2)..end];
					whole += text[(i + 1)..(end + 1)];
					i = end;
				}
				string set = next == 'P' ? null : Set(name), without = !inSet && next is 'D' or 'W' or 'S' or 'H' or 'V' ? Set(char.ToLowerInvariant(next).ToString()) : null;
				net.Append(set != null ? inSet ? set : "[" + set + "]" : without != null ? "[^" + without + "]" : whole);
			} else if (inSet && c == '[' && i + 1 < text.Length && text[i + 1] != '^') {
				nested++; // [a[bc]] is [abc]
			} else if (inSet && nested > 0 && c == ']') {
				nested--;
			} else if (inSet) {
				net.Append(c);
				inSet = c != ']' || text[i - 1] == '[' && (i < 2 || text[i - 2] != '\\') || text[i - 1] == '^' && text[i - 2] == '[';
			} else if (c == '[') {
				net.Append(c);
				inSet = true;
			} else if (c == '+' && i > 0 && (text[i - 1] is '*' or '+' or '?' or '}') && (i < 2 || text[i - 2] != '\\')) {
				// Without giving back is only faster.
			} else net.Append(c == '.' && !all ? @"[^\n\r\u0085\u2028\u2029]" : c);
		}
		return net.ToString();
	}
	public static Pattern Compile(string text) => new(text, 0);
	public static Pattern Compile(string text, int flags) => new(text, flags);
	public static string Quote(string s) => "\\Q" + s + "\\E";
	public static bool Matches(string regex, CharSequence s) => Compile(regex).Matcher(s).Matches();
	public Matcher Matcher(CharSequence s) => new(this, s.ToString());
	public Matcher Matcher(string s) => new(this, s);
	public string GetPattern() => text;
	public string[] Split(CharSequence s) => s.ToString().SplitRegex(text);
	public override string ToString() => text;
}
/// <summary>In C# a class cannot have a method of its own name.</summary>
public static class PatternExtensions { public static string Pattern(this Pattern p) => p.ToString(); }
public sealed class Matcher(Pattern pattern, string text) {
	private Regex.Match match;
	private int next;
	private static readonly Regex.Regex reference = new(@"\\(.)|\$(\d)|\$\{(\w+)\}", Regex.RegexOptions.Singleline);
	private static string Fill(string with, Regex.Match m) => reference.Replace(with, r => r.Groups[1].Success ? r.Groups[1].Value : r.Groups[2].Success ? m.Groups[int.Parse(r.Groups[2].Value)].Value : m.Groups[r.Groups[3].Value].Value);
	public bool Matches() => (match = pattern.whole.Match(text)).Success;
	public bool LookingAt() => (match = pattern.regex.Match(text)).Success && match.Index == 0;
	public bool Find() {
		if (next > text.Length) return false;
		match = pattern.regex.Match(text, next);
		next = match.Success ? match.Length == 0 ? match.Index + 1 : match.Index + match.Length : text.Length + 1;
		return match.Success;
	}
	public bool Find(int from) { next = from; return Find(); }
	private Regex.Match Now => match is { Success: true } ? match : throw new System.InvalidOperationException("No match found");
	public string Group() => Now.Value;
	public string Group(int i) => Now.Groups[i] is { Success: true } g ? g.Value : i > GroupCount() ? throw new System.IndexOutOfRangeException("No group " + i) : null;
	public string Group(string name) => Now.Groups[name] is { Success: true } g ? g.Value : null;
	public int GroupCount() => pattern.regex.GetGroupNumbers().Length - 1;
	public int Start() => Now.Index;
	public int Start(int i) => Now.Groups[i].Success ? Now.Groups[i].Index : -1;
	public int End() => Now.Index + Now.Length;
	public int End(int i) => Now.Groups[i].Success ? Now.Groups[i].Index + Now.Groups[i].Length : -1;
	public Matcher Reset() { (match, next) = (null, 0); return this; }
	public Matcher Reset(CharSequence s) { text = s.ToString(); return Reset(); }
	public string ReplaceAll(string with) => pattern.regex.Replace(text, m => Fill(with, m));
	public string ReplaceFirst(string with) => pattern.regex.Replace(text, m => Fill(with, m), 1);
	public static string QuoteReplacement(string s) => s.Replace("\\", "\\\\").Replace("$", "\\$");
}
