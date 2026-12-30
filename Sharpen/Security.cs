using System.Security.Cryptography;

namespace Sharpen;

public class GeneralSecurityException : System.Exception { public GeneralSecurityException() { } public GeneralSecurityException(string message) : base(message) { } }
public class NoSuchAlgorithmException(string message) : GeneralSecurityException(message) { }
public class KeyManagementException : GeneralSecurityException { }
public class InvalidKeyException : GeneralSecurityException { }
public class CertificateException : GeneralSecurityException { public CertificateException() { } public CertificateException(string message) : base(message) { } }
public class CertPathBuilderException : GeneralSecurityException { }
public class CertPathValidatorException : GeneralSecurityException { }

public abstract class MessageDigestSpi {
	protected internal abstract void EngineUpdate(byte b);
	protected internal abstract void EngineUpdate(byte[] b, int off, int len);
	protected internal abstract byte[] EngineDigest();
	protected internal abstract void EngineReset();
	protected internal virtual int EngineGetDigestLength() => 0;
}
public abstract class MessageDigest(string name) : MessageDigestSpi {
	private sealed class Net(string name, IncrementalHash hash) : MessageDigest(name) {
		protected internal override void EngineUpdate(byte b) => hash.AppendData(new System.ReadOnlySpan<byte>(in b));
		protected internal override void EngineUpdate(byte[] b, int off, int len) => hash.AppendData(b, off, len);
		protected internal override byte[] EngineDigest() => hash.GetHashAndReset();
		protected internal override void EngineReset() => hash.GetHashAndReset();
		protected internal override int EngineGetDigestLength() => hash.HashLengthInBytes;
	}
	public static MessageDigest GetInstance(string name) => new Net(name, IncrementalHash.CreateHash(name.ToUpperInvariant() switch {
		"SHA-1" or "SHA1" or "SHA" => HashAlgorithmName.SHA1,
		"SHA-256" => HashAlgorithmName.SHA256,
		"SHA-512" => HashAlgorithmName.SHA512,
		"MD5" => HashAlgorithmName.MD5,
		_ => throw new NoSuchAlgorithmException(name + " MessageDigest not available")
	}));
	public string GetAlgorithm() => name;
	public int GetDigestLength() => EngineGetDigestLength();
	public virtual void Update(byte b) => EngineUpdate(b);
	public virtual void Update(byte[] b) => EngineUpdate(b, 0, b.Length);
	public virtual void Update(byte[] b, int off, int len) => EngineUpdate(b, off, len);
	public virtual void Update(ByteBuffer b) {
		EngineUpdate(b.Array(), b.ArrayOffset() + b.Position(), b.Remaining());
		b.Position(b.Limit());
	}
	public virtual byte[] Digest() => EngineDigest();
	public virtual byte[] Digest(byte[] b) { Update(b); return Digest(); }
	public virtual void Reset() => EngineReset();
}
public class DigestInputStream(InputStream @in, MessageDigest md) : FilterInputStream(@in) {
	public virtual MessageDigest GetMessageDigest() => md;
	public override int Read() { int b = @in.Read(); if (b >= 0) md.Update((byte)b); return b; }
	public override int ReadInto(byte[] b, int off, int len) { int n = @in.ReadInto(b, off, len); if (n > 0) md.Update(b, off, n); return n; }
}
public class DigestOutputStream(OutputStream @out, MessageDigest md) : FilterOutputStream(@out) {
	private bool on = true;
	public virtual MessageDigest GetMessageDigest() => md;
	public virtual void On(bool value) => on = value;
	public override void Write(int b) { @out.Write(b); if (on) md.Update((byte)b); }
	public override void Write(byte[] b, int off, int len) { @out.Write(b, off, len); if (on) md.Update(b, off, len); }
}
public interface Key { byte[] GetEncoded(); }
public class SecretKeySpec(byte[] key, string name) : Key { public byte[] GetEncoded() => key; }
public class Mac(HashAlgorithmName name) {
	private byte[] key;
	public static Mac GetInstance(string name) => new(name.ToUpperInvariant() switch { "HMACSHA1" => HashAlgorithmName.SHA1, "HMACSHA256" => HashAlgorithmName.SHA256, _ => throw new NoSuchAlgorithmException(name) });
	public virtual void Init(Key k) => key = k.GetEncoded();
	public virtual byte[] DoFinal(byte[] b) {
		using IncrementalHash h = IncrementalHash.CreateHMAC(name, key);
		h.AppendData(b);
		return h.GetHashAndReset();
	}
}
