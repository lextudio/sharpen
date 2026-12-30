using System.IO.Compression;

namespace Sharpen;

public interface Checksum { void Update(int b); void Update(byte[] b, int off, int len); long GetValue(); void Reset(); }
public class CRC32 : Checksum {
	private static readonly uint[] table = Table();
	private uint crc = ~0u;
	private static uint[] Table() {
		uint[] t = new uint[8 * 256];
		for (uint i = 0; i < 256; i++) {
			uint c = i;
			for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ c >> 1 : c >> 1;
			t[i] = c;
		}
		for (int i = 256; i < t.Length; i++) t[i] = t[i - 256] >> 8 ^ t[t[i - 256] & 255];
		return t;
	}
	public virtual void Update(int b) => crc = crc >> 8 ^ table[(crc ^ (uint)b) & 255];
	public virtual void Update(byte[] b) => Update(b, 0, b.Length);
	public virtual void Update(byte[] b, int off, int len) {
		uint c = crc, d;
		uint[] t = table;
		for (; len >= 8; len -= 8, off += 8) {
			c ^= System.BitConverter.ToUInt32(b, off);
			d = System.BitConverter.ToUInt32(b, off + 4);
			c = t[1792 + (c & 255)] ^ t[1536 + (c >> 8 & 255)] ^ t[1280 + (c >> 16 & 255)] ^ t[1024 + (c >> 24)] ^ t[768 + (d & 255)] ^ t[512 + (d >> 8 & 255)] ^ t[256 + (d >> 16 & 255)] ^ t[d >> 24];
		}
		for (; len > 0; len--) c = c >> 8 ^ t[(c ^ b[off++]) & 255];
		crc = c;
	}
	public virtual long GetValue() => ~crc;
	public virtual void Reset() => crc = ~0u;
}
public class CheckedOutputStream(OutputStream @out, Checksum sum) : FilterOutputStream(@out) {
	public override void Write(int b) { @out.Write(b); sum.Update(b); }
	public override void Write(byte[] b, int off, int len) { @out.Write(b, off, len); sum.Update(b, off, len); }
	public virtual Checksum GetChecksum() => sum;
}
public class DataFormatException : System.Exception { public DataFormatException() { } public DataFormatException(string message) : base(message) { } }
public class ZipException(string message) : System.IO.IOException(message) { }

/// <summary>Compresses with zlib of .NET.</summary>
public class Deflater(int level, bool raw) {
	public const int NO_FLUSH = 0, SYNC_FLUSH = 2, FULL_FLUSH = 3;
	private bool pending;
	/// <summary>With a flush all that was given comes out, so that the other side can read it.</summary>
	public virtual int Deflate(byte[] b, int off, int len, int flush) {
		if (flush != NO_FLUSH && pending) {
			Zip.Flush();
			pending = false;
		}
		return Deflate(b, off, len);
	}
	public const int NO_COMPRESSION = 0, BEST_SPEED = 1, BEST_COMPRESSION = 9, DEFAULT_COMPRESSION = -1;
	private readonly System.IO.MemoryStream made = new();
	private System.IO.Stream zip;
	private int taken;
	private bool ending, closed;
	public Deflater() : this(DEFAULT_COMPRESSION) { }
	public Deflater(int level) : this(level, false) { }
	private System.IO.Stream Zip => zip ??= Make();
	private System.IO.Stream Make() {
		ZLibCompressionOptions options = new() { CompressionLevel = level < 0 ? 6 : level };
		return raw ? new DeflateStream(made, options, true) : new ZLibStream(made, options, true);
	}
	public virtual void SetInput(byte[] b) => SetInput(b, 0, b.Length);
	public virtual void SetInput(byte[] b, int off, int len) { Zip.Write(b, off, len); pending = true; }
	public virtual void Finish() => ending = true;
	/// <summary>What was given is taken at once.</summary>
	public virtual bool NeedsInput() => true;
	public virtual bool Finished() => closed && taken == made.Length;
	public virtual int Deflate(byte[] b) => Deflate(b, 0, b.Length);
	public virtual int Deflate(byte[] b, int off, int len) {
		if (ending && !closed) {
			// Without any input the stream of .NET writes nothing at all.
			bool isEmpty = zip == null;
			Zip.Dispose();
			closed = true;
			if (made.Length == 0 && isEmpty) made.Write(raw ? [3, 0] : [0x78, 0x9c, 3, 0, 0, 0, 0, 1]);
		}
		int n = (int)System.Math.Min(len, made.Length - taken);
		System.Array.Copy(made.GetBuffer(), taken, b, off, n);
		taken += n;
		if (!closed && taken == made.Length) {
			made.SetLength(0);
			taken = 0;
		}
		return n;
	}
	public virtual void Reset() {
		zip?.Dispose();
		zip = null;
		made.SetLength(0);
		(taken, ending, closed) = (0, false, false);
	}
	public virtual void End() => Reset();
}

/// <summary>Reads deflate (RFC 1951) and zlib (RFC 1950). The one of .NET does not say where the compressed data ends, which a pack file needs.</summary>
public class Inflater(bool raw) {
	private enum State { Head, Block, StoredSize, Stored, Sizes, Lengths, Data, Copy, Check, Done }
	private static readonly ushort[] lengthBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
	private static readonly byte[] lengthBits = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 }, order = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
	private static readonly ushort[] distanceBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
	private static readonly byte[] distanceBits = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
	private static readonly Code fixedLengths = Fixed(), fixedDistances = new(Filled(30, 5), 30);

	/// <summary>A Huffman code: a table for the first nine bits, and the canonical search for longer ones.</summary>
	private sealed class Code {
		private const int Quick = 9;
		private readonly ushort[] count = new ushort[16], symbols, quick = new ushort[1 << Quick];
		internal readonly bool complete;
		internal Code(byte[] sizes, int n) {
			symbols = new ushort[n];
			for (int i = 0; i < n; i++) count[sizes[i]]++;
			int left = 1;
			for (int size = 1; size < 16; size++) if ((left = (left << 1) - count[size]) < 0) throw new DataFormatException("over-subscribed code");
			complete = left == 0;
			ushort[] at = new ushort[16];
			int[] first = new int[16];
			for (int size = 1; size < 15; size++) at[size + 1] = (ushort)(at[size] + count[size]);
			for (int size = 1, code = 0; size < 16; size++) {
				first[size] = code;
				code = code + count[size] << 1;
			}
			for (int i = 0; i < n; i++) {
				int size = sizes[i];
				if (size == 0) continue;
				symbols[at[size]++] = (ushort)i;
				int code = first[size]++;
				if (size > Quick) continue;
				int turned = 0;
				for (int b = 0; b < size; b++) turned |= (code >> b & 1) << size - 1 - b;
				for (; turned < quick.Length; turned += 1 << size) quick[turned] = (ushort)(i << 4 | size);
			}
			count[0] = 0;
		}
		/// <summary>The symbol and its size, or a negative size if there are not enough bits.</summary>
		internal int Read(ulong bits, int have, out int size) {
			int found = quick[bits & (1 << Quick) - 1];
			if (found != 0) {
				size = found & 15;
				if (size > have) size = -1;
				return found >> 4;
			}
			int code = 0, first = 0, index = 0;
			for (size = 1; size < 16; size++) {
				if (size > have) {
					size = -1;
					return 0;
				}
				code |= (int)(bits >> size - 1 & 1);
				int n = count[size];
				if (code - n < first) return symbols[index + (code - first)];
				index += n;
				first = first + n << 1;
				code <<= 1;
			}
			throw new DataFormatException("invalid code");
		}
	}
	private static byte[] Filled(int n, byte size) {
		byte[] all = new byte[n];
		System.Array.Fill(all, size);
		return all;
	}
	private static Code Fixed() {
		byte[] sizes = Filled(288, 8);
		System.Array.Fill(sizes, (byte)9, 144, 112);
		System.Array.Fill(sizes, (byte)7, 256, 24);
		return new Code(sizes, 288);
	}

	private readonly byte[] window = new byte[32768], sizes = new byte[320];
	private byte[] input = System.Array.Empty<byte>();
	private int pos, end, have, at, literals, distances, codes, done, copy, from;
	private ulong bits;
	private bool last;
	private uint sumA = 1, sumB;
	private long read, written;
	private Code lengthCode, distanceCode;
	private State state = raw ? State.Block : State.Head;

	public Inflater() : this(false) { }
	public virtual void SetInput(byte[] b) => SetInput(b, 0, b.Length);
	public virtual void SetInput(byte[] b, int off, int len) => (input, pos, end) = (b, off, off + len);
	public virtual int GetRemaining() => end - pos;
	public virtual bool NeedsInput() => pos >= end;
	public virtual bool NeedsDictionary() => false;
	public virtual bool Finished() => state == State.Done;
	public virtual long GetBytesRead() => read;
	public virtual long GetBytesWritten() => written;
	public virtual int GetTotalIn() => (int)read;
	public virtual int GetTotalOut() => (int)written;
	public virtual void End() => input = System.Array.Empty<byte>();
	public virtual void Reset() {
		(pos, end, have, at, copy, bits, last, sumA, sumB, read, written, made) = (0, 0, 0, 0, 0, 0, false, 1, 0, 0, 0, 0);
		state = raw ? State.Block : State.Head;
	}

	private void Fill() {
		for (; have <= 56 && pos < end; have += 8, read++) bits |= (ulong)input[pos++] << have;
	}
	private bool Need(int n) {
		if (have < n) Fill();
		return have >= n;
	}
	private int Take(int n) {
		int value = (int)(bits & (1UL << n) - 1);
		bits >>= n;
		have -= n;
		return value;
	}

	public virtual int Inflate(byte[] b) => Inflate(b, 0, b.Length);
	public virtual int Inflate(byte[] b, int off, int len) {
		int to = off;
		// Also without room for output: something empty ends in this way.
		Run(b, ref to, off + len);
		// Only bytes of the input that is there now can be left, as a step that lacked bits needs all of those before.
		int back = System.Math.Min(have >> 3, state == State.Done || len > 0 && to == off + len ? 8 : 0);
		if (back > 0) {
			pos -= back;
			read -= back;
			have -= back << 3;
			bits &= (1UL << have) - 1;
		}
		int n = to - off;
		if (!raw) {
			for (int i = off; i < to; ) {
				int stop = System.Math.Min(to, i + 5552);
				for (; i < stop; i++) sumB += sumA += b[i];
				sumA %= 65521;
				sumB %= 65521;
			}
			if (state == State.Check) {
				CheckSum();
			}
		}
		written += n;
		return n;
	}
	private void CheckSum() {
		if (!Need(32 + (have & 7))) return;
		Take(have & 7);
		uint sum = 0;
		for (int i = 0; i < 4; i++) sum = sum << 8 | (uint)Take(8);
		if (sum != (sumB << 16 | sumA)) throw new DataFormatException("incorrect data check");
		state = State.Done;
		int back = have >> 3;
		pos -= back;
		read -= back;
		have = 0;
		bits = 0;
	}

	private void Run(byte[] b, ref int to, int limit) {
		while (true) {
			switch (state) {
				case State.Head:
					if (!Need(16)) return;
					int cmf = Take(8), flg = Take(8);
					if ((cmf << 8 | flg) % 31 != 0) throw new DataFormatException("incorrect header check");
					if ((cmf & 15) != 8 || cmf >> 4 > 7) throw new DataFormatException("unknown compression method");
					if ((flg & 32) != 0) throw new DataFormatException("need dictionary");
					state = State.Block;
					break;
				case State.Block:
					if (last) {
						if (raw) {
							Take(have & 7);
							state = State.Done;
						} else state = State.Check;
						return;
					}
					if (!Need(3)) return;
					last = Take(1) != 0;
					switch (Take(2)) {
						case 0: state = State.StoredSize; break;
						case 1: (lengthCode, distanceCode, state) = (fixedLengths, fixedDistances, State.Data); break;
						case 2: state = State.Sizes; break;
						default: throw new DataFormatException("invalid block type");
					}
					break;
				case State.StoredSize:
					if (!Need(32 + (have & 7))) return;
					Take(have & 7);
					copy = Take(16);
					if ((copy ^ 0xffff) != Take(16)) throw new DataFormatException("invalid stored block lengths");
					state = State.Stored;
					break;
				case State.Stored:
					while (copy > 0) {
						if (to == limit) return;
						if (have >= 8) Put(b, ref to, (byte)Take(8));
						else if (pos < end) {
							read++;
							Put(b, ref to, input[pos++]);
						} else return;
						copy--;
					}
					state = State.Block;
					break;
				case State.Sizes:
					if (!Need(14)) return;
					(literals, distances, codes, done) = (Take(5) + 257, Take(5) + 1, Take(4) + 4, 0);
					if (literals > 286 || distances > 30) throw new DataFormatException("too many length or distance symbols");
					System.Array.Clear(sizes);
					state = State.Lengths;
					lengthCode = null;
					break;
				case State.Lengths:
					if (lengthCode == null) {
						for (; done < codes; done++) {
							if (!Need(3)) return;
							sizes[order[done]] = (byte)Take(3);
						}
						lengthCode = new Code(sizes, 19);
						if (!lengthCode.complete) throw new DataFormatException("invalid code lengths set");
						System.Array.Clear(sizes);
						done = 0;
					}
					while (done < literals + distances) {
						Fill();
						int symbol = lengthCode.Read(bits, have, out int size);
						if (size < 0) return;
						if (symbol < 16) {
							Take(size);
							sizes[done++] = (byte)symbol;
							continue;
						}
						int extra = symbol == 16 ? 2 : symbol == 17 ? 3 : 7;
						if (have < size + extra) return;
						Take(size);
						int times = Take(extra) + (symbol == 18 ? 11 : 3);
						if (symbol == 16 && done == 0 || done + times > literals + distances) throw new DataFormatException("invalid bit length repeat");
						byte value = symbol == 16 ? sizes[done - 1] : (byte)0;
						while (times-- > 0) sizes[done++] = value;
					}
					if (sizes[256] == 0) throw new DataFormatException("invalid code -- missing end-of-block");
					lengthCode = new Code(sizes, literals);
					distanceCode = new Code(sizes[literals..(literals + distances)], distances);
					state = State.Data;
					break;
				case State.Data:
					while (true) {
						if (have < 48) Fill();
						int symbol = lengthCode.Read(bits, have, out int size);
						if (size < 0) return;
						if (symbol < 256) {
							if (to == limit) return;
							Take(size);
							Put(b, ref to, (byte)symbol);
							continue;
						}
						if (symbol == 256) {
							Take(size);
							state = State.Block;
							break;
						}
						symbol -= 257;
						if (symbol >= 29) throw new DataFormatException("invalid literal/length code");
						int more = lengthBits[symbol];
						if (have < size + more) return;
						int far = distanceCode.Read(bits >> size + more, have - size - more, out int farSize);
						if (farSize < 0) return;
						if (far >= 30) throw new DataFormatException("invalid distance code");
						if (have < size + more + farSize + distanceBits[far]) return;
						if (to == limit) return;
						Take(size);
						copy = lengthBase[symbol] + Take(more);
						Take(farSize);
						int distance = distanceBase[far] + Take(distanceBits[far]);
						if (distance > made) throw new DataFormatException("invalid distance too far back");
						from = at - distance & 32767;
						state = State.Copy;
						break;
					}
					break;
				case State.Copy:
					for (; copy > 0; copy--) {
						if (to == limit) return;
						Put(b, ref to, window[from]);
						from = from + 1 & 32767;
					}
					state = State.Data;
					break;
				default:
					return;
			}
		}
	}
	private long made;
	private void Put(byte[] b, ref int to, byte value) {
		b[to++] = window[at] = value;
		at = at + 1 & 32767;
		made++;
	}
}
public class DeflaterOutputStream(OutputStream @out, Deflater def, int size) : FilterOutputStream(@out) {
	protected internal readonly Deflater def = def;
	private readonly byte[] buf = new byte[System.Math.Max(size, 512)];
	private bool ended;
	public DeflaterOutputStream(OutputStream @out) : this(@out, new Deflater()) { }
	public DeflaterOutputStream(OutputStream @out, Deflater def) : this(@out, def, 8192) { }
	private void Drain() {
		for (int n; (n = def.Deflate(buf, 0, buf.Length)) > 0; ) @out.Write(buf, 0, n);
	}
	public override void Write(int b) => Write(new[] { (byte)b }, 0, 1);
	public override void Write(byte[] b, int off, int len) {
		if (len == 0) return;
		def.SetInput(b, off, len);
		Drain();
	}
	public virtual void Finish() {
		if (def.Finished()) return;
		def.Finish();
		Drain();
	}
	public override void Close() {
		if (ended) return;
		Finish();
		ended = true;
		@out.Close();
	}
}
public class InflaterInputStream(InputStream @in, Inflater inf, int size) : FilterInputStream(@in) {
	protected internal Inflater inf = inf;
	protected internal byte[] buf = new byte[size];
	protected internal int len;
	private bool eof;
	public InflaterInputStream(InputStream @in) : this(@in, new Inflater()) { }
	public InflaterInputStream(InputStream @in, Inflater inf) : this(@in, inf, 512) { }
	protected virtual void Fill() {
		len = @in.Read(buf, 0, buf.Length);
		if (len <= 0) throw new System.IO.EndOfStreamException("Unexpected end of ZLIB input stream");
		inf.SetInput(buf, 0, len);
	}
	public override int Read() {
		byte[] one = new byte[1];
		return Read(one, 0, 1) < 1 ? -1 : one[0];
	}
	public override int Read(byte[] b, int off, int len) {
		if (len == 0) return 0;
		if (eof) return -1;
		try {
			while (true) {
				int n = inf.Inflate(b, off, len);
				if (n > 0) return n;
				if (inf.Finished()) {
					eof = true;
					return -1;
				}
				if (inf.NeedsInput()) Fill();
			}
		} catch (DataFormatException e) {
			throw new ZipException(e.Message);
		}
	}
	public override long Skip(long n) {
		byte[] b = new byte[512];
		long all = 0;
		while (all < n && Read(b, 0, (int)System.Math.Min(b.Length, n - all)) is var r && r > 0) all += r;
		return all;
	}
	public override int Available() => eof ? 0 : 1;
	public override bool MarkSupported() => false;
}
/// <summary>Reads the stream of Java as one of .NET.</summary>
internal sealed class AsNet(InputStream @in, OutputStream @out) : System.IO.Stream {
	public override bool CanRead => @in != null;
	public override bool CanWrite => @out != null;
	public override bool CanSeek => false;
	public override long Length => throw new System.NotSupportedException();
	public override long Position { get => throw new System.NotSupportedException(); set => throw new System.NotSupportedException(); }
	public override int Read(byte[] b, int off, int len) => System.Math.Max(0, @in.Read(b, off, len));
	public override void Write(byte[] b, int off, int len) => @out.Write(b, off, len);
	public override void Flush() => @out?.Flush();
	public override long Seek(long n, System.IO.SeekOrigin from) => throw new System.NotSupportedException();
	public override void SetLength(long n) => throw new System.NotSupportedException();
}
public class GZIPInputStream(InputStream @in) : NetInputStream(new GZipStream(new AsNet(@in, null), CompressionMode.Decompress)) {
	private readonly InputStream @in = @in;
	public override void Close() { base.Close(); @in.Close(); }
}
public class GZIPOutputStream(OutputStream @out) : NetOutputStream(new GZipStream(new AsNet(null, @out), CompressionLevel.Optimal)) {
	private readonly OutputStream @out = @out;
	public virtual void Finish() => of.Dispose();
	public override void Close() { base.Close(); @out.Close(); }
}
