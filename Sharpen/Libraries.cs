using System.Linq;

namespace Sharpen;

// Small stand-ins for the three libraries that JGit uses.

public interface Logger {
	static Logger GetLogger(string name) => LoggerFactory.GetLogger(name);
	bool IsLoggable(Level level) => IsInfoEnabled();
	void Log(Level level, string text) => Info(text);
	void Log(Level level, string text, System.Exception e) => Warn(text, e);
	void Fine(string text) => Debug(text);
	void Warning(string text) => Warn(text);
	bool IsDebugEnabled(); bool IsInfoEnabled(); bool IsWarnEnabled(); bool IsErrorEnabled(); bool IsTraceEnabled();
	void Trace(string text, params object[] all); void Debug(string text, params object[] all); void Info(string text, params object[] all); void Warn(string text, params object[] all); void Error(string text, params object[] all);
	void Debug(string text, System.Exception e) => Debug(text, new object[] { e });
	void Warn(string text, System.Exception e) => Warn(text, new object[] { e });
	void Error(string text, System.Exception e) => Error(text, new object[] { e });
}
/// <summary>Whoever wants the log sets Write; the level is trace, debug, info, warn or error.</summary>
public static class LoggerFactory {
	public static System.Action<string, string, string, System.Exception> Write;
	private sealed class Log(string name) : Logger {
		private void To(string level, string text, object[] all) {
			if (Write == null) return;
			int next = 0;
			string full = System.Text.RegularExpressions.Regex.Replace(text ?? "null", @"\{\}", _ => next < all.Length ? Strings.Of(all[next++]) : "{}");
			Write(level, name, full, next < all.Length ? all[^1] as System.Exception : null);
		}
		public bool IsTraceEnabled() => false;
		public bool IsDebugEnabled() => Write != null;
		public bool IsInfoEnabled() => Write != null;
		public bool IsWarnEnabled() => Write != null;
		public bool IsErrorEnabled() => Write != null;
		public void Trace(string text, params object[] all) { }
		public void Debug(string text, params object[] all) => To("debug", text, all);
		public void Info(string text, params object[] all) => To("info", text, all);
		public void Warn(string text, params object[] all) => To("warn", text, all);
		public void Error(string text, params object[] all) => To("error", text, all);
	}
	public static Logger GetLogger(System.Type t) => new Log(t.FullName);
	public static Logger GetLogger(string name) => new Log(name);
}

/// <summary>MurmurHash3 for 32 bits, as published by Austin Appleby in the public domain.</summary>
public static class MurmurHash3 {
	public static int Hash32x86(byte[] b, int off, int len, int seed) {
		uint h = (uint)seed;
		static uint Mix(uint k) => System.Numerics.BitOperations.RotateLeft(k * 0xcc9e2d51, 15) * 0x1b873593;
		int i = 0;
		for (; i + 4 <= len; i += 4) h = System.Numerics.BitOperations.RotateLeft(h ^ Mix(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(new System.ReadOnlySpan<byte>(b, off + i, 4))), 13) * 5 + 0xe6546b64;
		uint rest = 0;
		for (int k = len - 1; k >= i; k--) rest = rest << 8 | b[off + k];
		h ^= Mix(rest) ^ (uint)len;
		h = (h ^ h >> 16) * 0x85ebca6b;
		h = (h ^ h >> 13) * 0xc2b2ae35;
		return (int)(h ^ h >> 16);
	}
}

public interface IntIterator { bool HasNext(); int Next(); }
/// <summary>
/// A set of bits as words of 64 bits, stored as git describes it for the bitmaps of a pack ("ewah"): after each word that says how many
/// equal words follow and how many others, come those others.
/// </summary>
public class EWAHCompressedBitmap : Iterable<int?> {
	public static EWAHCompressedBitmap BitmapOf(params int[] all) {
		EWAHCompressedBitmap b = new();
		foreach (int i in all.OrderBy(i => i)) b.Set(i);
		return b;
	}
	public const int WORD_IN_BITS = 64;
	private ulong[] words;
	private int used, bits;
	public EWAHCompressedBitmap() : this(4) { }
	public EWAHCompressedBitmap(int size) => words = new ulong[System.Math.Max(4, size)];
	private EWAHCompressedBitmap(ulong[] words, int bits) => (this.words, used, this.bits) = (words, words.Length, bits);

	private void Need(int n) {
		if (n > words.Length) System.Array.Resize(ref words, System.Math.Max(n, words.Length * 2));
	}
	/// <summary>Only a bit after all that are there can be set.</summary>
	public virtual bool Set(int i) {
		if (i < bits) return false;
		Need((i >> 6) + 1);
		words[i >> 6] |= 1UL << (i & 63);
		used = (i >> 6) + 1;
		bits = i + 1;
		return true;
	}
	public virtual bool Get(int i) => i >> 6 < used && (words[i >> 6] >> (i & 63) & 1) != 0;
	public virtual void AddWord(long word) => AddWord(word, 64);
	public virtual void AddWord(long word, int count) {
		int at = bits + 63 >> 6;
		Need(at + 1);
		words[at] = (ulong)word;
		used = at + 1;
		bits = at * 64 + count;
	}
	public virtual void AddStreamOfEmptyWords(bool ones, long count) {
		int at = bits + 63 >> 6;
		Need(at + (int)count);
		System.Array.Fill(words, ones ? ~0UL : 0, at, (int)count);
		used = at + (int)count;
		bits = used * 64;
	}
	private EWAHCompressedBitmap With(EWAHCompressedBitmap o, System.Func<ulong, ulong, ulong> f) {
		ulong[] all = new ulong[System.Math.Max(used, o.used)];
		for (int i = 0; i < all.Length; i++) all[i] = f(i < used ? words[i] : 0, i < o.used ? o.words[i] : 0);
		return new(all, System.Math.Max(bits, o.bits));
	}
	public virtual EWAHCompressedBitmap And(EWAHCompressedBitmap o) => With(o, (a, b) => a & b);
	public virtual EWAHCompressedBitmap AndNot(EWAHCompressedBitmap o) => With(o, (a, b) => a & ~b);
	public virtual EWAHCompressedBitmap Or(EWAHCompressedBitmap o) => With(o, (a, b) => a | b);
	public virtual EWAHCompressedBitmap Xor(EWAHCompressedBitmap o) => With(o, (a, b) => a ^ b);
	public virtual int Cardinality() {
		int n = 0;
		for (int i = 0; i < used; i++) n += System.Numerics.BitOperations.PopCount(words[i]);
		return n;
	}
	public virtual int SizeInBits() => bits;
	public virtual int SizeInBytes() => Stored().Item1.Count * 8;
	public virtual void Trim() { }
	private System.Collections.Generic.IEnumerable<int> All() {
		for (int i = 0; i < used; i++) for (ulong w = words[i]; w != 0; w &= w - 1) yield return i * 64 + System.Numerics.BitOperations.TrailingZeroCount(w);
	}
	private sealed class Ints(System.Collections.Generic.IEnumerable<int> all) : IntIterator {
		private readonly Iterator<int> i = new EnumeratorIterator<int>(all);
		public bool HasNext() => i.HasNext();
		public int Next() => i.Next();
	}
	public virtual IntIterator IntIterator() => new Ints(All());
	public virtual Iterator<int?> Iterator() => new EnumeratorIterator<int?>(All().Select(i => (int?)i));

	/// <summary>The words as they are stored, and where the last one is that describes others.</summary>
	private (System.Collections.Generic.List<ulong>, int) Stored() {
		System.Collections.Generic.List<ulong> all = new();
		int marker = 0;
		for (int i = 0; i < used || all.Count == 0; ) {
			ulong same = i < used && words[i] == ~0UL ? 1UL : 0, run = 0, other = 0;
			marker = all.Count;
			all.Add(0);
			while (i < used && run < uint.MaxValue && words[i] == (same == 1 ? ~0UL : 0)) (run, i) = (run + 1, i + 1);
			while (i < used && other < int.MaxValue && words[i] != 0 && words[i] != ~0UL) {
				all.Add(words[i++]);
				other++;
			}
			all[marker] = same | run << 1 | other << 33;
		}
		return (all, marker);
	}
	public virtual void Serialize(DataOutput to) {
		(System.Collections.Generic.List<ulong> all, int marker) = Stored();
		to.WriteInt(bits);
		to.WriteInt(all.Count);
		foreach (ulong w in all) to.WriteLong((long)w);
		to.WriteInt(marker);
	}
	public virtual void Deserialize(DataInput from) {
		int count = from.ReadInt(), size = from.ReadInt();
		(used, bits) = (0, 0);
		words = new ulong[System.Math.Max(4, count + 63 >> 6)];
		for (int i = 0; i < size; ) {
			ulong marker = (ulong)from.ReadLong();
			i++;
			AddStreamOfEmptyWords((marker & 1) != 0, (long)(marker >> 1 & uint.MaxValue));
			for (ulong n = marker >> 33; n > 0; n--, i++) AddWord(from.ReadLong());
		}
		from.ReadInt();
		bits = count;
	}
	public override bool Equals(object o) => o is EWAHCompressedBitmap b && Xor(b).Cardinality() == 0;
	public override int GetHashCode() => All().Aggregate(0, (h, i) => h * 31 + i);
	public override string ToString() => "{" + string.Join(",", All()) + "}";
}
