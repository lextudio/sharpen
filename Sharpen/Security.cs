using System.Security.Cryptography;

namespace Sharpen;

public class GeneralSecurityException : System.Exception { public GeneralSecurityException() { } public GeneralSecurityException(string message) : base(message) { } public GeneralSecurityException(string message, System.Exception cause) : base(message, cause) { } public GeneralSecurityException(System.Exception cause) : base(Throwables.TextOf(cause), cause) { } }
public class SignatureException(string message) : GeneralSecurityException(message) { }
public class DigestException(string message) : GeneralSecurityException(message) { }
public class NoSuchProviderException(string message) : GeneralSecurityException(message) { }
public class InvalidAlgorithmParameterException(string message) : GeneralSecurityException(message) { }
public class InvalidKeySpecException : GeneralSecurityException { public InvalidKeySpecException(string message) : base(message) { } public InvalidKeySpecException(string message, System.Exception cause) : base(message, cause) { } public InvalidKeySpecException(System.Exception cause) : base(cause) { } }
public class NoSuchAlgorithmException : GeneralSecurityException { public NoSuchAlgorithmException(string message) : base(message) { } public NoSuchAlgorithmException(string message, System.Exception cause) : base(message, cause) { } }
public class KeyManagementException : GeneralSecurityException { }
public class InvalidKeyException : GeneralSecurityException { public InvalidKeyException() { } public InvalidKeyException(string message) : base(message) { } public InvalidKeyException(string message, System.Exception cause) : base(message, cause) { } }
public class CertificateException : GeneralSecurityException { public CertificateException() { } public CertificateException(string message) : base(message) { } }
public class CertPathBuilderException : GeneralSecurityException { }
public class CertPathValidatorException : GeneralSecurityException { }

public abstract class MessageDigestSpi {
	protected abstract void EngineUpdate(byte b);
	protected abstract void EngineUpdate(byte[] b, int off, int len);
	protected abstract byte[] EngineDigest();
	protected abstract void EngineReset();
	protected virtual int EngineGetDigestLength() => 0;
}
public abstract class MessageDigest(string name) : MessageDigestSpi {
	private sealed class Net(string name, IncrementalHash hash) : MessageDigest(name) {
		protected override void EngineUpdate(byte b) => hash.AppendData(new System.ReadOnlySpan<byte>(in b));
		protected override void EngineUpdate(byte[] b, int off, int len) => hash.AppendData(b, off, len);
		protected override byte[] EngineDigest() => hash.GetHashAndReset();
		protected override void EngineReset() => hash.GetHashAndReset();
		protected override int EngineGetDigestLength() => hash.HashLengthInBytes;
	}
	public static MessageDigest GetInstance(string name) => new Net(name, IncrementalHash.CreateHash(name.ToUpperInvariant() switch {
		"SHA-1" or "SHA1" or "SHA" => HashAlgorithmName.SHA1,
		"SHA-256" or "SHA256" => HashAlgorithmName.SHA256, // Java takes the names without a hyphen, too.
		"SHA-384" or "SHA384" => HashAlgorithmName.SHA384,
		"SHA-512" or "SHA512" => HashAlgorithmName.SHA512,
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
	public virtual int Digest(byte[] into, int off, int len) { byte[] b = Digest(); if (len < b.Length) throw new DigestException("Length must be at least " + b.Length); b.CopyTo(into, off); return b.Length; }
	public virtual byte[] Digest(byte[] b) { Update(b); return Digest(); }
	public virtual void Reset() => EngineReset();
}
public class DigestInputStream(InputStream @in, MessageDigest md) : FilterInputStream(@in) {
	public virtual MessageDigest GetMessageDigest() => md;
	public override int Read() { int b = @in.Read(); if (b >= 0) md.Update((byte)b); return b; }
	public override int Read(byte[] b, int off, int len) { int n = @in.Read(b, off, len); if (n > 0) md.Update(b, off, n); return n; }
}
public class DigestOutputStream(OutputStream @out, MessageDigest md) : FilterOutputStream(@out) {
	private bool on = true;
	public virtual MessageDigest GetMessageDigest() => md;
	public virtual void On(bool value) => on = value;
	public override void Write(int b) { @out.Write(b); if (on) md.Update((byte)b); }
	public override void Write(byte[] b, int off, int len) { @out.Write(b, off, len); if (on) md.Update(b, off, len); }
}
public interface Key { string GetAlgorithm(); string GetFormat(); byte[] GetEncoded(); }
public class SecretKeySpec(byte[] key, string name) : SecretKey, KeySpec { public string GetAlgorithm() => name; public string GetFormat() => "RAW"; public byte[] GetEncoded() => key; }
public class Mac {
	private readonly HashAlgorithmName name;
	private IncrementalHash hash;
	private Mac(HashAlgorithmName name) => this.name = name;
	public static Mac GetInstance(string name) => new(name.ToUpperInvariant() switch {
		"HMACMD5" => HashAlgorithmName.MD5, "HMACSHA1" => HashAlgorithmName.SHA1, "HMACSHA256" => HashAlgorithmName.SHA256, "HMACSHA384" => HashAlgorithmName.SHA384, "HMACSHA512" => HashAlgorithmName.SHA512,
		_ => throw new NoSuchAlgorithmException(name)
	});
	public virtual void Init(Key k) => hash = IncrementalHash.CreateHMAC(name, k.GetEncoded());
	public virtual void Update(byte[] b) => hash.AppendData(b);
	public virtual void Update(byte[] b, int off, int len) => hash.AppendData(b, off, len);
	public virtual byte[] DoFinal() => hash.GetHashAndReset();
	public virtual byte[] DoFinal(byte[] b) { Update(b); return DoFinal(); }
	public virtual void DoFinal(byte[] into, int off) => hash.GetHashAndReset(new System.Span<byte>(into, off, into.Length - off));
}

// What the keys of java.security are asked for. SshdSharp makes them with BouncyCastle.
public interface PublicKey : Key { }
public interface PrivateKey : Key { void Destroy() => throw new DestroyFailedException(); }
public class DestroyFailedException : GeneralSecurityException { }
public class KeyPair(PublicKey open, PrivateKey secret) { public PublicKey GetPublic() => open; public PrivateKey GetPrivate() => secret; }
public interface RSAKey { BigInteger GetModulus(); }
public interface RSAPublicKey : PublicKey, RSAKey { BigInteger GetPublicExponent(); }
public interface RSAPrivateKey : PrivateKey, RSAKey { BigInteger GetPrivateExponent(); }
public interface RSAPrivateCrtKey : RSAPrivateKey { BigInteger GetPublicExponent(); BigInteger GetPrimeP(); BigInteger GetPrimeQ(); BigInteger GetPrimeExponentP(); BigInteger GetPrimeExponentQ(); BigInteger GetCrtCoefficient(); }
public interface DSAParams { BigInteger GetP(); BigInteger GetQ(); BigInteger GetG(); }
public interface DSAKey { DSAParams GetParams(); }
public interface DSAPublicKey : PublicKey, DSAKey { BigInteger GetY(); }
public interface DSAPrivateKey : PrivateKey, DSAKey { BigInteger GetX(); }
public interface EdDSAKey : Key { }
public interface EdDSAPublicKey : PublicKey, EdDSAKey { }
public interface EdDSAPrivateKey : PrivateKey, EdDSAKey { EdDSAPublicKey GetPublicKey(); }
public interface DHPublicKey : PublicKey { BigInteger GetY(); }
public interface AlgorithmParameterSpec { }
public interface KeySpec { }
public class X509EncodedKeySpec(byte[] key) : KeySpec { public virtual byte[] GetEncoded() => key; }
public class PKCS8EncodedKeySpec(byte[] key) : KeySpec { private readonly byte[] key = (byte[])key.Clone(); public virtual byte[] GetEncoded() => key; }
public interface SecretKey : Key { }
public interface Principal { string GetName(); }
public abstract class Certificate { public abstract byte[] GetEncoded(); public abstract PublicKey GetPublicKey(); }
