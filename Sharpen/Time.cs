using System.Globalization;
using System.Linq;

namespace Sharpen;

public class DateTimeException(string message) : RuntimeException(message) { }
public class DateTimeParseException(string message) : DateTimeException(message) { }
public class ParseException(string message, int at) : System.Exception(message) { public int GetErrorOffset() => at; }

public interface TemporalField { }
public sealed class ChronoField : TemporalField { public static readonly ChronoField HOUR_OF_DAY = new(), YEAR = new(), MONTH_OF_YEAR = new(), DAY_OF_MONTH = new(), MINUTE_OF_HOUR = new(), SECOND_OF_MINUTE = new(); }
public interface TemporalUnit { Duration GetDuration(); }
public sealed class ChronoUnit(Duration length) : TemporalUnit {
	public static readonly ChronoUnit NANOS = new(Duration.OfNanos(1)), MICROS = new(Duration.OfNanos(1000)), MILLIS = new(Duration.OfMillis(1)), SECONDS = new(Duration.OfSeconds(1)), MINUTES = new(Duration.OfSeconds(60)), HOURS = new(Duration.OfSeconds(3600)), DAYS = new(Duration.OfSeconds(86400));
	public Duration GetDuration() => length;
}
public interface TemporalAmount { }
public interface TemporalQuery<out R> { R QueryFrom(TemporalAccessor t); }
public sealed class TemporalQueryLambda<R>(System.Func<TemporalAccessor, R> body) : TemporalQuery<R> { public R QueryFrom(TemporalAccessor t) => body(t); }
public interface TemporalAccessor { bool IsSupported(TemporalField f); }
public interface Temporal : TemporalAccessor { }

public sealed class Duration : TemporalAmount, Comparable<Duration> {
	public static readonly Duration ZERO = new(0, 0);
	internal readonly long seconds;
	internal readonly int nanos;
	private Duration(long seconds, int nanos) => (this.seconds, this.nanos) = (seconds, nanos);
	internal static Duration Of(System.Int128 nanos) {
		System.Int128 s = nanos / 1000000000, n = nanos % 1000000000;
		return n < 0 ? new((long)s - 1, (int)n + 1000000000) : new((long)s, (int)n);
	}
	private System.Int128 All => (System.Int128)seconds * 1000000000 + nanos;
	/// <summary>Nanoseconds below the tick of .NET are cut off; what .NET cannot hold, as "forever", is its longest time.</summary>
	public static implicit operator System.TimeSpan(Duration of) {
		System.ArgumentNullException.ThrowIfNull(of);
		return new((long)System.Int128.Clamp(of.All / 100, long.MinValue, long.MaxValue));
	}
	public static implicit operator Duration(System.TimeSpan of) => Of((System.Int128)of.Ticks * 100);
	public static Duration OfNanos(long n) => Of(n);
	public static Duration OfMillis(long n) => Of((System.Int128)n * 1000000);
	public static Duration OfSeconds(long n) => new(n, 0);
	public static Duration OfMinutes(long n) => new(n * 60, 0);
	public static Duration OfHours(long n) => new(n * 3600, 0);
	public static Duration OfDays(long n) => new(n * 86400, 0);
	public static Duration Between(Instant a, Instant b) => Of(b.All - a.All);
	public long GetSeconds() => seconds;
	public int GetNano() => nanos;
	public bool IsNegative() => seconds < 0;
	public bool IsZero() => seconds == 0 && nanos == 0;
	public Duration Plus(Duration o) => Of(All + o.All);
	public Duration Minus(Duration o) => Of(All - o.All);
	public Duration MultipliedBy(long n) => Of(All * n);
	public Duration DividedBy(long n) => Of(All / n);
	public long ToNanos() => (long)All;
	public long ToMillis() => (long)(All / 1000000);
	public long ToSeconds() => seconds;
	public long ToMinutes() => seconds / 60;
	public long ToHours() => seconds / 3600;
	public long ToDays() => seconds / 86400;
	public int ToMillisPart() => nanos / 1000000;
	public int ToSecondsPart() => (int)(seconds % 60);
	public int ToMinutesPart() => (int)(seconds / 60 % 60);
	public int CompareTo(Duration o) => All.CompareTo(o.All);
	public override bool Equals(object o) => o is Duration d && d.All == All;
	public override int GetHashCode() => All.GetHashCode();
	public override string ToString() => "PT" + (seconds + nanos / 1e9).ToString(CultureInfo.InvariantCulture) + "S";
}

public sealed class Instant : Temporal, Comparable<Instant> {
	public static readonly Instant EPOCH = new(0, 0), MAX = new(31556889864403199, 999999999), MIN = new(-31557014167219200, 0);
	private readonly long seconds;
	private readonly int nanos;
	private Instant(long seconds, int nanos) => (this.seconds, this.nanos) = (seconds, nanos);
	internal System.Int128 All => (System.Int128)seconds * 1000000000 + nanos;
	private static Instant Of(System.Int128 all) => Duration.Of(all) is var d ? new(d.seconds, d.nanos) : null;
	internal static Instant Of(System.DateTime t) => Of((System.Int128)(t.Ticks - System.DateTime.UnixEpoch.Ticks) * 100);
	internal System.DateTime ToNet() => seconds > 253402300799 ? System.DateTime.SpecifyKind(System.DateTime.MaxValue, System.DateTimeKind.Utc) : seconds < -62135596800 ? System.DateTime.SpecifyKind(System.DateTime.MinValue, System.DateTimeKind.Utc) : System.DateTime.UnixEpoch.AddTicks(seconds * 10000000 + nanos / 100);
	/// <summary>In UTC. Nanoseconds below the tick of .NET are cut off; a time outside of what .NET holds is its first or last one.</summary>
	public static implicit operator System.DateTimeOffset(Instant of) {
		System.ArgumentNullException.ThrowIfNull(of);
		return new(of.ToNet());
	}
	public static implicit operator Instant(System.DateTimeOffset of) => Of(of.UtcDateTime);
	public static Instant Now() => Of(System.DateTime.UtcNow);
	public static Instant OfEpochMilli(long n) => Of((System.Int128)n * 1000000);
	public static Instant OfEpochSecond(long n) => new(n, 0);
	public static Instant OfEpochSecond(long n, long nanos) => Of((System.Int128)n * 1000000000 + nanos);
	public long GetEpochSecond() => seconds;
	public int GetNano() => nanos;
	public long ToEpochMilli() => seconds * 1000 + nanos / 1000000;
	public bool IsBefore(Instant o) => CompareTo(o) < 0;
	public bool IsAfter(Instant o) => CompareTo(o) > 0;
	public Instant Plus(TemporalAmount d) => Of(All + (System.Int128)((Duration)d).seconds * 1000000000 + ((Duration)d).nanos);
	public Instant Minus(TemporalAmount d) => Of(All - (System.Int128)((Duration)d).seconds * 1000000000 - ((Duration)d).nanos);
	public Instant Minus(long n, TemporalUnit u) => Minus(u.GetDuration().MultipliedBy(n));
	public Instant Plus(long n, TemporalUnit u) => Plus(u.GetDuration().MultipliedBy(n));
	public Instant PlusNanos(long n) => Of(All + n);
	public Instant PlusMillis(long n) => Of(All + (System.Int128)n * 1000000);
	public Instant PlusSeconds(long n) => Of(All + (System.Int128)n * 1000000000);
	public Instant TruncatedTo(TemporalUnit u) {
		System.Int128 unit = (System.Int128)u.GetDuration().seconds * 1000000000 + u.GetDuration().nanos, rest = All % unit;
		return Of(All - (rest < 0 ? rest + unit : rest));
	}
	public ZonedDateTime AtZone(ZoneId z) => LocalDateTime.OfInstant(this, z).AtZone(z);
	public bool IsSupported(TemporalField f) => false;
	public int CompareTo(Instant o) => All.CompareTo(o.All);
	public override bool Equals(object o) => o is Instant i && i.seconds == seconds && i.nanos == nanos;
	public override int GetHashCode() => (int)(seconds ^ seconds >>> 32) + 51 * nanos;
	public override string ToString() => ToNet().ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + (nanos == 0 ? "" : "." + nanos.ToString("D9").TrimEnd('0')) + "Z";
}

public class ZoneRules(ZoneId of) { public ZoneOffset GetOffset(Instant i) => ZoneOffset.OfTotalSeconds(of.OffsetAt(i.ToNet())); }
public class ZoneId {
	private protected readonly System.TimeZoneInfo zone;
	private protected ZoneId(System.TimeZoneInfo zone) => this.zone = zone;
	internal static ZoneId Of(System.TimeZoneInfo zone) => new(zone);
	public static ZoneId SystemDefault() => new(System.TimeZoneInfo.Local);
	public static ZoneId Of(string id) {
		if (id is "Z" or "UTC" or "GMT") return new(System.TimeZoneInfo.Utc);
		try {
			return id[0] is '+' or '-' ? ZoneOffset.Of(id) : id.StartsWith("GMT", System.StringComparison.Ordinal) ? ZoneOffset.Of(id[3..]) : new ZoneId(System.TimeZoneInfo.FindSystemTimeZoneById(id));
		} catch (System.TimeZoneNotFoundException) {
			throw new DateTimeException("Unknown time-zone ID: " + id);
		}
	}
	internal System.TimeZoneInfo Net => zone;
	internal virtual int OffsetAt(System.DateTime utc) => (int)zone.GetUtcOffset(utc).TotalSeconds;
	public virtual ZoneRules GetRules() => new(this);
	public virtual string GetId() => zone.Id;
	public override bool Equals(object o) => o is ZoneId z && z.zone.Equals(zone);
	public override int GetHashCode() => zone.GetHashCode();
	public override string ToString() => GetId();
}
public sealed class ZoneOffset : ZoneId, TemporalAccessor {
	public bool IsSupported(TemporalField f) => false;
	public static readonly ZoneOffset UTC = OfTotalSeconds(0);
	private readonly int seconds;
	private ZoneOffset(int seconds, string id) : base(System.TimeZoneInfo.CreateCustomTimeZone(id, System.TimeSpan.FromMinutes(System.Math.Clamp(seconds / 60, -14 * 60, 14 * 60)), id, id)) => this.seconds = seconds;
	public static ZoneOffset OfTotalSeconds(int seconds) => System.Math.Abs(seconds) > 18 * 3600 ? throw new DateTimeException("Zone offset not in valid range: -18:00 to +18:00")
		: new(seconds, seconds == 0 ? "Z" : (seconds < 0 ? "-" : "+") + $"{System.Math.Abs(seconds) / 3600:D2}:{System.Math.Abs(seconds) / 60 % 60:D2}");
	public static ZoneOffset OfHours(int h) => OfTotalSeconds(h * 3600);
	public static ZoneOffset OfHoursMinutes(int h, int m) => m is < -59 or > 59 || h > 0 && m < 0 || h < 0 && m > 0 ? throw new DateTimeException("Zone offset minutes not in valid range") : OfTotalSeconds(h * 3600 + m * 60);
	public static new ZoneOffset Of(string id) {
		string d = id.Replace(":", "");
		return OfTotalSeconds((d[0] == '-' ? -1 : 1) * (int.Parse(d[1..3]) * 3600 + (d.Length > 3 ? int.Parse(d[3..5]) * 60 : 0)));
	}
	public int GetTotalSeconds() => seconds;
	internal override int OffsetAt(System.DateTime utc) => seconds;
}
public sealed class LocalDate(System.DateTime day) : TemporalAccessor {
	internal readonly System.DateTime day = day;
	public static LocalDate From(TemporalAccessor t) => new(LocalDateTime.TimeOf(t, false).Date);
	public static LocalDate Parse(CharSequence s, DateTimeFormatter f) => f.ParseDate(s.ToString());
	public Zoned AtStartOfDay(ZoneId zone) => AtStartOfDay().AtZone(zone);
	public LocalDateTime AtStartOfDay() => new(day);
	public bool IsSupported(TemporalField f) => f == ChronoField.YEAR;
}
public sealed class LocalDateTime(System.DateTime time) : Temporal {
	public static readonly LocalDateTime MAX = new(System.DateTime.MaxValue);
	internal readonly System.DateTime time = System.DateTime.SpecifyKind(time, System.DateTimeKind.Unspecified);
	internal static System.DateTime TimeOf(TemporalAccessor t, bool must) => t switch {
		LocalDateTime l => l.time,
		ZonedDateTime z => z.local,
		ZoneOffset => System.DateTime.MinValue,
		Parsed p when p.hasTime || !must => p.time,
		_ => throw new DateTimeException("Unable to obtain LocalDateTime from TemporalAccessor: " + t)
	};
	public static LocalDateTime Parse(CharSequence s, DateTimeFormatter f) => From(f.Parse(s));
	public static LocalDateTime From(TemporalAccessor t) => new(TimeOf(t, true));
	public static LocalDateTime OfInstant(Instant i, ZoneId z) => new(i.ToNet().AddSeconds(z.OffsetAt(i.ToNet())));
	public ZonedDateTime AtZone(ZoneId z) => new(time, z);
	public OffsetDateTime AtOffset(ZoneOffset o) => new(time, o);
	public LocalDateTime MinusSeconds(long n) => new(time.AddSeconds(-n));
	public LocalDateTime MinusMinutes(long n) => new(time.AddMinutes(-n));
	public LocalDateTime MinusHours(long n) => new(time.AddHours(-n));
	public LocalDateTime MinusDays(long n) => new(time.AddDays(-n));
	public LocalDateTime MinusWeeks(long n) => new(time.AddDays(-7 * n));
	public LocalDateTime MinusMonths(long n) => new(time.AddMonths((int)-n));
	public LocalDateTime MinusYears(long n) => new(time.AddYears((int)-n));
	public bool IsSupported(TemporalField f) => true;
	public override bool Equals(object o) => o is LocalDateTime l && l.time == time;
	public override int GetHashCode() => time.GetHashCode();
	public override string ToString() => time.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
}
public class Zoned(System.DateTime local, ZoneId zone) : Temporal {
	internal readonly System.DateTime local = local;
	internal readonly ZoneId zone = zone;
	internal int Offset => zone is ZoneOffset o ? o.GetTotalSeconds() : (int)zone.Net.GetUtcOffset(local).TotalSeconds;
	public virtual Instant ToInstant() => Instant.Of(System.DateTime.SpecifyKind(local, System.DateTimeKind.Utc).AddSeconds(-Offset));
	public bool IsSupported(TemporalField f) => true;
}
public class ChronoZonedDateTime<D>(System.DateTime local, ZoneId zone) : Zoned(local, zone) { }
public class ZonedDateTime(System.DateTime local, ZoneId zone) : ChronoZonedDateTime<LocalDate>(local, zone) { public ZoneId GetZone() => zone; }
public sealed class OffsetDateTime(System.DateTime local, ZoneId zone) : ZonedDateTime(local, zone) {
	public static OffsetDateTime From(TemporalAccessor t) => t is Parsed { hasTime: true, offset: { } o } p ? new(p.time, ZoneOffset.OfTotalSeconds(o)) : throw new DateTimeException("Unable to obtain OffsetDateTime from TemporalAccessor: " + t);
	public static OffsetDateTime Parse(CharSequence s, DateTimeFormatter f) => From(f.Parse(s));
}
internal sealed class Parsed : TemporalAccessor {
	internal System.DateTime time;
	internal bool hasTime;
	internal int? offset;
	public bool IsSupported(TemporalField f) => f != ChronoField.HOUR_OF_DAY || hasTime;
}
public sealed class FormatStyle { public static readonly FormatStyle FULL = new(), LONG = new(), MEDIUM = new(), SHORT = new(); }

/// <summary>A pattern of letters, for writing and for reading.</summary>
internal static class DatePattern {
	private static System.Collections.Generic.IEnumerable<(char Letter, string Text)> Parts(string pattern) {
		for (int i = 0; i < pattern.Length; ) {
			int from = i;
			if (pattern[i] == '\'') {
				int end = pattern.IndexOf('\'', i + 1);
				yield return ('\0', end == i + 1 ? "'" : pattern[(i + 1)..end]);
				i = end + 1;
			} else if (char.IsAsciiLetter(pattern[i])) {
				while (i < pattern.Length && pattern[i] == pattern[from]) i++;
				yield return (pattern[from], pattern[from..i]);
			} else yield return ('\0', pattern[i++].ToString());
		}
	}
	internal static string Offset(int seconds, string colon) => (seconds < 0 ? "-" : "+") + (System.Math.Abs(seconds) / 3600).ToString("D2") + colon + (System.Math.Abs(seconds) / 60 % 60).ToString("D2");
	internal static string Write(string pattern, CultureInfo c, System.DateTime t, int offset, int nanos) => string.Concat(Parts(pattern).Select(p => p.Letter switch {
		'\0' => p.Text,
		'y' or 'u' => p.Text.Length == 2 ? (t.Year % 100).ToString("D2") : t.Year.ToString("D" + p.Text.Length),
		'M' or 'L' => p.Text.Length > 3 ? c.DateTimeFormat.GetMonthName(t.Month) : p.Text.Length == 3 ? c.DateTimeFormat.GetAbbreviatedMonthName(t.Month) : t.Month.ToString("D" + p.Text.Length),
		'E' => p.Text.Length > 3 ? c.DateTimeFormat.GetDayName(t.DayOfWeek) : c.DateTimeFormat.GetAbbreviatedDayName(t.DayOfWeek),
		'd' => t.Day.ToString("D" + p.Text.Length),
		'H' => t.Hour.ToString("D" + p.Text.Length),
		'h' => ((t.Hour + 11) % 12 + 1).ToString("D" + p.Text.Length),
		'm' => t.Minute.ToString("D" + p.Text.Length),
		's' => t.Second.ToString("D" + p.Text.Length),
		'S' => nanos.ToString("D9").PadRight(p.Text.Length, '0')[..p.Text.Length],
		'n' => nanos.ToString("D" + p.Text.Length),
		'a' => t.Hour < 12 ? "AM" : "PM",
		'Z' => Offset(offset, ""),
		'X' => offset == 0 ? "Z" : Offset(offset, p.Text.Length == 3 ? ":" : ""),
		'x' => Offset(offset, p.Text.Length == 3 ? ":" : ""),
		'z' or 'V' => offset == 0 ? "UTC" : "GMT" + Offset(offset, ":"),
		_ => throw new System.ArgumentException("Unknown pattern letter: " + p.Letter)
	}));
	/// <summary>Null if the text is another one; at says how far it was read.</summary>
	internal static Parsed Read(string pattern, CultureInfo c, string s, bool strict, out int at) {
		int pos = 0, year = 1970, month = 1, day = 1, hour = 0, minute = 0, second = 0, half = -1;
		System.DayOfWeek? week = null;
		Parsed r = new();
		at = 0;
		var parts = Parts(pattern).ToArray();
		int Digits(int least, int most) {
			int from = pos;
			while (pos < s.Length && pos - from < most && char.IsAsciiDigit(s[pos])) pos++;
			return pos - from < least ? -1 : int.Parse(s[from..pos], CultureInfo.InvariantCulture);
		}
		int Name(string[] full, string[] brief) {
			foreach (string[] names in new[] { full, brief }) for (int i = 0; i < names.Length; i++) if (names[i].Length > 0 && string.Compare(s, pos, names[i], 0, names[i].Length, System.StringComparison.OrdinalIgnoreCase) == 0) {
				pos += names[i].Length;
				return i;
			}
			return -1;
		}
		for (int k = 0; k < parts.Length; k++) {
			(char letter, string text) = parts[k];
			at = pos;
			bool joined = k + 1 < parts.Length && parts[k + 1].Letter is not ('\0' or 'Z' or 'X' or 'x' or 'a');
			int n = text.Length, value = 0;
			switch (letter) {
				case '\0':
					if (string.CompareOrdinal(s, pos, text, 0, n) != 0) return null;
					pos += n;
					break;
				case 'y' or 'u':
					value = Digits(strict ? n : 1, joined || strict && n == 2 ? n : 9);
					year = n == 2 && value < 100 ? 2000 + value : value;
					break;
				case 'M' or 'L': value = month = n >= 3 ? Name(c.DateTimeFormat.MonthNames, c.DateTimeFormat.AbbreviatedMonthNames) + 1 : Digits(strict ? n : 1, joined || strict ? 2 : 9); if (month == 0) return null; break;
				case 'E': value = Name(c.DateTimeFormat.DayNames, c.DateTimeFormat.AbbreviatedDayNames); week = (System.DayOfWeek)value; break;
				case 'd': value = day = Digits(strict ? n : 1, 2); break;
				case 'H' or 'h': value = hour = Digits(strict ? n : 1, 2); r.hasTime = true; break;
				case 'm': value = minute = Digits(strict ? n : 1, 2); break;
				case 's': value = second = Digits(strict ? n : 1, 2); break;
				case 'S' or 'n': value = Digits(1, 9); break;
				case 'a': value = half = Name(new[] { "AM", "PM" }, new[] { "am", "pm" }); break;
				case 'Z' or 'X' or 'x' or 'z':
					if (letter is 'X' && pos < s.Length && s[pos] == 'Z') {
						pos++;
						r.offset = 0;
						break;
					}
					if (pos >= s.Length || s[pos] is not ('+' or '-')) return null;
					int sign = s[pos++] == '-' ? -1 : 1, hours = Digits(2, 2);
					if (pos < s.Length && s[pos] == ':') pos++;
					int minutes = Digits(2, 2);
					if (hours < 0 || minutes < 0) return null;
					r.offset = sign * (hours * 3600 + minutes * 60);
					break;
				default: throw new System.ArgumentException("Unknown pattern letter: " + letter);
			}
			if (value < 0) return null;
		}
		if (half == 1 && hour < 12) hour += 12;
		if (half == 0 && hour == 12) hour = 0;
		if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > System.DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59) return null;
		r.time = new(year, month, day, hour, minute, second);
		if (week != null && week != r.time.DayOfWeek) return null;
		at = pos;
		return r;
	}
}
public sealed class DateTimeFormatter(string pattern, CultureInfo culture, ZoneId zone) {
	public static readonly DateTimeFormatter BASIC_ISO_DATE = new("yyyyMMdd", CultureInfo.InvariantCulture, null);
	/// <summary>The patterns without the optional parts at the end, the longest first.</summary>
	internal string[] shorter = System.Array.Empty<string>();
	/// <summary>What the first of the queries says that can do something with it.</summary>
	public TemporalAccessor ParseBest(CharSequence s, params TemporalQuery<object>[] queries) {
		TemporalAccessor parsed = null;
		foreach (string one in shorter.Prepend(pattern)) {
			if (DatePattern.Read(one, culture, s.ToString(), true, out int at) is not { } p || at != s.Length()) continue;
			parsed = p;
			break;
		}
		if (parsed == null) throw new DateTimeParseException("Text '" + s + "' could not be parsed");
		foreach (TemporalQuery<object> query in queries) {
			try {
				return (TemporalAccessor)query.QueryFrom(parsed);
			} catch (DateTimeException) { }
		}
		throw new DateTimeParseException("Text '" + s + "' has none of the parts that are asked for");
	}
	internal LocalDate ParseDate(string s) => System.DateTime.TryParseExact(s, pattern, culture, DateTimeStyles.None, out System.DateTime day) ? new(day) : throw new DateTimeParseException("Text '" + s + "' could not be parsed at index 0");
	public static DateTimeFormatter OfPattern(string p) => new(p, Locale.GetDefault().Culture, null);
	public static DateTimeFormatter OfPattern(string p, Locale l) => new(p, l.Culture, null);
	public static DateTimeFormatter OfLocalizedDateTime(FormatStyle s) => new(null, Locale.GetDefault().Culture, null);
	// As Java writes the middle length for the only language that is asked for.
	private string Local(System.DateTime t) => culture.TwoLetterISOLanguageName == "en" ? t.ToString("MMM d, yyyy, h:mm:ss tt", culture) : t.ToString("G", culture);
	public DateTimeFormatter WithLocale(Locale l) => new(pattern, l.Culture, zone);
	public DateTimeFormatter WithZone(ZoneId z) => new(pattern, culture, z);
	public string Format(TemporalAccessor t) {
		int nanos = 0;
		if (t is Instant i) {
			nanos = i.GetNano();
			t = i.AtZone(zone ?? throw new DateTimeException("Unsupported field"));
		} else if (t is Zoned z && zone != null) t = z.ToInstant().AtZone(zone);
		System.DateTime time = LocalDateTime.TimeOf(t, false);
		return pattern == null ? Local(time) : DatePattern.Write(pattern, culture, time, (t as Zoned)?.Offset ?? (t as ZoneOffset)?.GetTotalSeconds() ?? 0, nanos);
	}
	public TemporalAccessor Parse(CharSequence s) => DatePattern.Read(pattern, culture, s.ToString(), true, out int at) is { } p && at == s.Length() ? p : throw new DateTimeParseException("Text '" + s + "' could not be parsed at index " + at);
}

/// <summary>For numbers of a fixed width; an optional part goes to the end.</summary>
public sealed class DateTimeFormatterBuilder {
	private readonly System.Collections.Generic.List<string> shorter = new();
	private string pattern = "";
	public DateTimeFormatterBuilder AppendValue(TemporalField f, int width) {
		char letter = f == ChronoField.YEAR ? 'y' : f == ChronoField.MONTH_OF_YEAR ? 'M' : f == ChronoField.DAY_OF_MONTH ? 'd' : f == ChronoField.HOUR_OF_DAY ? 'H' : f == ChronoField.MINUTE_OF_HOUR ? 'm' : f == ChronoField.SECOND_OF_MINUTE ? 's'
			: throw new System.ArgumentException("Unknown field");
		pattern += new string(letter, width);
		return this;
	}
	public DateTimeFormatterBuilder OptionalStart() {
		shorter.Insert(0, pattern);
		return this;
	}
	public DateTimeFormatter ToFormatter(Locale l) => new(pattern, l.Culture, null) { shorter = shorter.ToArray() };
}

public class Date(long millis) : Comparable<Date> {
	public Date() : this(JavaSystem.CurrentTimeMillis()) { }
	public static Date From(Instant i) => new(i.ToEpochMilli());
	public virtual Instant ToInstant() => Instant.OfEpochMilli(millis);
	public virtual long GetTime() => millis;
	public virtual int CompareTo(Date o) => millis.CompareTo(o.GetTime());
	public override bool Equals(object o) => o is Date d && d.GetTime() == millis;
	public override int GetHashCode() => (int)(millis ^ millis >>> 32);
	public override string ToString() => ToInstant().ToString();
}
public class TimeZone(ZoneId zone) {
	public static TimeZone GetDefault() => new(ZoneId.SystemDefault());
	public static TimeZone GetTimeZone(ZoneId z) => new(z);
	public static TimeZone GetTimeZone(string id) {
		try {
			return new(ZoneId.Of(id));
		} catch (DateTimeException) {
			return new(ZoneOffset.UTC);
		}
	}
	public virtual int GetOffset(long millis) => zone.OffsetAt(Instant.OfEpochMilli(millis).ToNet()) * 1000;
	public virtual int GetRawOffset() => (int)zone.Net.BaseUtcOffset.TotalMilliseconds;
	public virtual string GetID() => zone.GetId();
	public virtual ZoneId ToZoneId() => zone;
	public override bool Equals(object o) => o is TimeZone t && t.ToZoneId().Equals(zone);
	public override int GetHashCode() => zone.GetHashCode();
}
public class Calendar(TimeZone zone) {
	public const int YEAR = 1, MONTH = 2, WEEK_OF_YEAR = 3, DATE = 5, HOUR_OF_DAY = 11, MINUTE = 12, SECOND = 13, MILLISECOND = 14;
	private System.DateTime time = System.DateTime.Now;
	public static Calendar GetInstance() => new(TimeZone.GetDefault());
	public virtual void Add(int field, int n) => time = field switch { YEAR => time.AddYears(n), MONTH => time.AddMonths(n), WEEK_OF_YEAR => time.AddDays(7 * n), DATE => time.AddDays(n), HOUR_OF_DAY => time.AddHours(n), MINUTE => time.AddMinutes(n), SECOND => time.AddSeconds(n), _ => time.AddMilliseconds(n) };
	public virtual int Get(int field) => field switch { YEAR => time.Year, MONTH => time.Month - 1, DATE => time.Day, HOUR_OF_DAY => time.Hour, MINUTE => time.Minute, SECOND => time.Second, _ => time.Millisecond };
	public virtual void Set(int field, int n) => Add(field, n - Get(field));
	public virtual void SetTimeInMillis(long millis) => time = LocalDateTime.OfInstant(Instant.OfEpochMilli(millis), zone.ToZoneId()).time;
	public virtual long GetTimeInMillis() => new ZonedDateTime(time, zone.ToZoneId()).ToInstant().ToEpochMilli();
	public virtual void SetTime(Date d) => SetTimeInMillis(d.GetTime());
	public virtual Date GetTime() => new(GetTimeInMillis());
	public virtual object Clone() => MemberwiseClone();
}
public class GregorianCalendar(TimeZone zone, Locale locale = null) : Calendar(zone) { public GregorianCalendar() : this(TimeZone.GetDefault()) { } }
public class DateFormat {
	public const int FULL = 0, LONG = 1, MEDIUM = 2, SHORT = 3, DEFAULT = 2;
	private protected string pattern;
	private protected CultureInfo culture;
	private protected TimeZone zone = TimeZone.GetDefault();
	private protected DateFormat(string pattern, Locale locale) => (this.pattern, culture) = (pattern, locale.Culture);
	public static DateFormat GetDateTimeInstance(int date, int time) => new(null, Locale.GetDefault());
	public virtual void SetLenient(bool on) { }
	public virtual void SetTimeZone(TimeZone z) => zone = z;
	public virtual string Format(Date d) {
		ZonedDateTime t = d.ToInstant().AtZone(zone.ToZoneId());
		return pattern == null ? t.local.ToString("G", culture) : DatePattern.Write(pattern, culture, t.local, t.Offset, d.ToInstant().GetNano());
	}
	public virtual Date Parse(string s) => DatePattern.Read(pattern, culture, s, false, out int at) is { } p
		? Date.From(new ZonedDateTime(p.time, p.offset is { } o ? ZoneOffset.OfTotalSeconds(o) : zone.ToZoneId()).ToInstant()) : throw new ParseException("Unparseable date: \"" + s + "\"", at);
}
public class SimpleDateFormat(string pattern, Locale locale) : DateFormat(pattern, locale) { public SimpleDateFormat(string pattern) : this(pattern, Locale.GetDefault()) { } }
