using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using Net = System.Collections.Generic;
using Regex = System.Text.RegularExpressions;

namespace Sharpen;

public class BindException(string message) : SocketException(message) { }
public class ConnectException(string message) : SocketException(message) { }
public class SocketException(string message) : System.IO.IOException(message) { }
public class UnknownHostException(string message) : System.IO.IOException(message) { }
public class MalformedURLException(string message) : System.IO.IOException(message) { }
public class ProtocolException(string message) : System.IO.IOException(message) { }
public class SSLHandshakeException(string message) : System.IO.IOException(message) { }
public class URISyntaxException(string input, string reason) : System.Exception(reason + ": " + input) { public string GetInput() => input; public string GetReason() => reason; }

/// <summary>An address as it was written.</summary>
public sealed class URI {
	private static readonly Regex.Regex form = new(@"^(?:([A-Za-z][A-Za-z0-9+.-]*):)?(?://(?:([^/?#@]*)@)?(\[[^\]/?#]*\]|[^:/?#]*)(?::(\d*))?)?([^?#]*)(?:\?([^#]*))?(?:#(.*))?$", Regex.RegexOptions.Singleline);
	internal readonly string text, scheme, user, host, path, query, fragment;
	internal readonly int port = -1;
	public URI(string text) {
		Regex.Match m = form.Match(text);
		if (!m.Success || text.Contains(' ')) throw new URISyntaxException(text, "Illegal character");
		string Part(int i) => m.Groups[i].Success ? m.Groups[i].Value : null;
		(this.text, scheme, user, host, path, query, fragment) = (text, Part(1), Part(2), string.IsNullOrEmpty(Part(3)) ? null : Part(3), Part(5), Part(6), Part(7));
		if (scheme == null && !text.StartsWith("//", System.StringComparison.Ordinal) && path.Split('/')[0].Contains(':')) throw new URISyntaxException(text, "Illegal character in scheme name");
		if (!string.IsNullOrEmpty(Part(4))) port = int.Parse(Part(4));
	}
	public URI(string scheme, string rest, string fragment) : this(scheme + ":" + Escape(rest, "/?:@") + (fragment == null ? "" : "#" + Escape(fragment, "/?"))) { }
	public URI(string scheme, string user, string host, int port, string path, string query, string fragment) : this(Join(scheme, Escape(user, ":"), host, port, Escape(path, "/"), Escape(query, "/?"), Escape(fragment, "/?"))) { }
	public static URI Create(string text) {
		try {
			return new URI(text);
		} catch (URISyntaxException e) {
			throw new System.ArgumentException(e.Message, e);
		}
	}
	private static string Join(string scheme, string user, string host, int port, string path, string query, string fragment) => (scheme == null ? "" : scheme + ":") + (host == null ? "" : "//" + (user == null ? "" : user + "@") + host + (port < 0 ? "" : ":" + port)) + path + (query == null ? "" : "?" + query) + (fragment == null ? "" : "#" + fragment);
	private static string Escape(string s, string allowed) => s == null ? null : string.Concat(System.Text.Encoding.UTF8.GetBytes(s).Select(b => b < 128 && (char.IsAsciiLetterOrDigit((char)b) || "-_.!~*'();:@&=+$,".Contains((char)b) || allowed.Contains((char)b)) ? ((char)b).ToString() : "%" + b.ToString("X2")));
	public URL ToURL() => new(text);
	public string GetScheme() => scheme;
	public string GetHost() => host;
	public int GetPort() => port;
	public string GetRawPath() => IsOpaque ? null : path;
	public string GetPath() => GetRawPath() is { } raw ? System.Uri.UnescapeDataString(raw) : null;
	public string GetQuery() => query == null ? null : System.Uri.UnescapeDataString(query);
	public string GetUserInfo() => user == null ? null : System.Uri.UnescapeDataString(user);
	public string GetFragment() => fragment == null ? null : System.Uri.UnescapeDataString(fragment);
	private bool IsOpaque => scheme != null && host == null && !path.StartsWith('/') && !text.StartsWith(scheme + "://", System.StringComparison.Ordinal);
	public URI Resolve(string other) => Resolve(Create(other));
	/// <summary>As RFC 2396 says it, with the empty path of the base taken as it is.</summary>
	public URI Resolve(URI other) {
		if (other.scheme != null || IsOpaque) return other;
		if (other.host != null) return new(Join(scheme, other.user, other.host, other.port, other.path, other.query, other.fragment));
		if (other.path == "" && other.query == null && other.fragment != null) return new(Join(scheme, user, host, port, path, query, other.fragment));
		int slash = path.LastIndexOf('/');
		return new(Join(scheme, user, host, port, other.path.StartsWith('/') ? other.path : Normalize((slash < 0 && scheme != null && other.path != "" ? "/" : path[..(slash + 1)]) + other.path), other.query, other.fragment));
	}
	public URI Normalize() => IsOpaque || Normalize(path) is var clean && clean == path ? this : new(Join(scheme, user, host, port, Normalize(path), query, fragment));
	/// <summary>Takes out "." and "x/..".</summary>
	private static string Normalize(string path) {
		Net.List<string> all = new();
		string[] names = path.Split('/', System.StringSplitOptions.RemoveEmptyEntries);
		foreach (string name in names) {
			if (name == ".") continue;
			if (name != ".." || all.Count == 0 || all[^1] == "..") all.Add(name);
			else all.RemoveAt(all.Count - 1);
		}
		if (!path.StartsWith('/') && all.Count > 0 && all[0] != names[0] && all[0].Contains(':')) all.Insert(0, ".");
		return (path.StartsWith('/') ? "/" : "") + string.Join('/', all) + (all.Count > 0 && (path.EndsWith('/') || names[^1] is "." || names[^1] is ".." && all[^1] != "..") ? "/" : "");
	}
	public string ToASCIIString() => string.Concat(System.Text.Encoding.UTF8.GetBytes(text).Select(b => b < 128 ? ((char)b).ToString() : "%" + b.ToString("X2")));
	public override bool Equals(object o) => o is URI u && u.text == text;
	public override int GetHashCode() => text.GetHashCode();
	public override string ToString() => text;
}
public sealed class URL {
	private readonly URI of;
	private static URI Parse(string text) {
		try {
			return new URI(text.Replace(" ", "%20"));
		} catch (URISyntaxException e) {
			throw new MalformedURLException(e.Message);
		}
	}
	private readonly System.Func<System.IO.Stream> open;
	/// <summary>Of something inside an assembly.</summary>
	internal URL(string text, System.Func<System.IO.Stream> open) : this(text) => this.open = open;
	public URL(string text) {
		of = Parse(text);
		if (of.scheme == null) throw new MalformedURLException("no protocol: " + text);
		if (of.scheme.ToLowerInvariant() is not ("http" or "https" or "file" or "ftp" or "jar")) throw new MalformedURLException("unknown protocol: " + of.scheme);
	}
	public URL(URL from, string text) : this(from == null || Parse(text).scheme != null ? text : new System.Uri(new System.Uri(from.ToString()), text).AbsoluteUri) { }
	public string GetProtocol() => of.scheme.ToLowerInvariant();
	public string GetHost() => of.host ?? "";
	public int GetPort() => of.port;
	public int GetDefaultPort() => GetProtocol() switch { "https" => 443, "http" => 80, "ftp" => 21, _ => -1 };
	public string GetPath() => of.path;
	public string GetQuery() => of.query;
	public string GetUserInfo() => of.user;
	public string GetFile() => of.path + (of.query == null ? "" : "?" + of.query);
	public URI ToURI() => of;
	public URLConnection OpenConnection() => OpenConnection(null);
	public URLConnection OpenConnection(Proxy p) => GetProtocol() switch { "https" => new HttpsURLConnection(this, p), "http" => new HttpURLConnection(this, p), _ => throw new System.IO.IOException("Cannot open " + this) };
	public InputStream OpenStream() => open != null ? new NetInputStream(open()) : GetProtocol() == "file" ? new FileInputStream(new System.Uri(of.text).LocalPath) : OpenConnection().GetInputStream();
	public override bool Equals(object o) => o is URL u && u.of.Equals(of);
	public override int GetHashCode() => of.GetHashCode();
	public string ToExternalForm() => of.text;
	public override string ToString() => of.text;
}
public static class URLEncoder { public static string Encode(string s, Charset cs) => string.Concat(cs.encoding.GetBytes(s).Select(b => b < 128 && (char.IsAsciiLetterOrDigit((char)b) || "-_.*".Contains((char)b)) ? ((char)b).ToString() : b == ' ' ? "+" : "%" + b.ToString("X2"))); }
public static class URLDecoder { public static string Decode(string s, Charset cs) => cs.encoding.GetString(System.Net.WebUtility.UrlDecodeToBytes(System.Text.Encoding.UTF8.GetBytes(s), 0, System.Text.Encoding.UTF8.GetByteCount(s))); }

public sealed class Proxy {
	internal readonly System.Net.IWebProxy of;
	private readonly ProxyType type;
	private readonly InetSocketAddress at;
	public static readonly Proxy NO_PROXY = new(null);
	/// <summary>The one of the system, which chooses for each address: it has no address of its own.</summary>
	public Proxy(System.Net.IWebProxy of) => (this.of, type) = (of, of == null ? ProxyType.DIRECT : ProxyType.HTTP);
	public Proxy(ProxyType type, InetSocketAddress at) {
		(this.type, this.at) = (type, at);
		of = new System.Net.WebProxy((type == ProxyType.SOCKS ? "socks5://" : "http://") + at.GetHostString() + ":" + at.GetPort());
	}
	public ProxyType Type() => type;
	public SocketAddress Address() => at;
}
public sealed class ProxyType : Enum {
	private static ProxyType Make(string name, int n) => (ProxyType)new ProxyType().Init(name, n);
	public static readonly ProxyType DIRECT = Make("DIRECT", 0), HTTP = Make("HTTP", 1), SOCKS = Make("SOCKS", 2);
}
public sealed class AuthenticatorRequestorType : Enum {
	private static AuthenticatorRequestorType Make(string name, int n) => (AuthenticatorRequestorType)new AuthenticatorRequestorType().Init(name, n);
	public static readonly AuthenticatorRequestorType PROXY = Make("PROXY", 0), SERVER = Make("SERVER", 1);
}
public class ProxySelector {
	public virtual void ConnectFailed(URI uri, SocketAddress to, System.IO.IOException e) { }
	private static ProxySelector selector = new();
	private static readonly Proxy system = new(HttpClient.DefaultProxy);
	public static ProxySelector GetDefault() => selector;
	public static void SetDefault(ProxySelector s) => selector = s;
	public virtual List<Proxy> Select(URI u) => Collections.SingletonList(system);
}
public class PasswordAuthentication(string user, char[] password) { public string GetUserName() => user; public char[] GetPassword() => password; }
public abstract class Authenticator {
	private static Authenticator chosen;
	private string host, prompt, scheme;
	private int port = -1;
	private AuthenticatorRequestorType kind;
	public static void SetDefault(Authenticator a) => chosen = a;
	public static PasswordAuthentication RequestPasswordAuthentication(string host, InetAddress address, int port, string protocol, string prompt, string scheme, URL url, AuthenticatorRequestorType kind) {
		if (chosen is not Authenticator a) return null;
		lock (a) {
			(a.host, a.port, a.prompt, a.scheme, a.kind) = (host, port, prompt, scheme, kind);
			return a.GetPasswordAuthentication();
		}
	}
	protected virtual PasswordAuthentication GetPasswordAuthentication() => null;
	protected internal string GetRequestingHost() => host;
	protected internal int GetRequestingPort() => port;
	protected internal string GetRequestingPrompt() => prompt;
	protected internal string GetRequestingScheme() => scheme;
	protected internal AuthenticatorRequestorType GetRequestorType() => kind;
}
public class HttpCookie(string name, string value) {
	private string domain, path;
	private long age = -1;
	private bool secure, http;
	private readonly long made = JavaSystem.CurrentTimeMillis();
	public static List<HttpCookie> Parse(string header) {
		string text = Regex.Regex.Replace(header, "^set-cookie2?:\\s*", "", Regex.RegexOptions.IgnoreCase);
		string[] parts = text.Split(';');
		int at = parts[0].IndexOf('=');
		if (at < 1) throw new System.ArgumentException("Invalid cookie name-value pair");
		HttpCookie c = new(parts[0][..at].Trim(), parts[0][(at + 1)..].Trim().Trim('"'));
		foreach (string p in parts.Skip(1)) {
			int i = p.IndexOf('=');
			string v = i < 0 ? "" : p[(i + 1)..].Trim().Trim('"');
			switch ((i < 0 ? p : p[..i]).Trim().ToLowerInvariant()) {
				case "domain": c.domain ??= v; break;
				case "path": c.path ??= v; break;
				case "secure": c.secure = true; break;
				case "httponly": c.http = true; break;
				case "max-age": if (long.TryParse(v, out long n)) c.age = n; break;
				case "expires": if (c.age == -1) c.age = System.DateTimeOffset.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? System.Math.Max(0, t.ToUnixTimeSeconds() - c.made / 1000) : 0; break;
			}
		}
		return Collections.SingletonList(c);
	}
	public string GetName() => name;
	public string GetValue() => value;
	public string GetDomain() => domain;
	public void SetDomain(string d) => domain = d?.ToLowerInvariant();
	public string GetPath() => path;
	public void SetPath(string p) => path = p;
	public long GetMaxAge() => age;
	public void SetMaxAge(long n) => age = n;
	public bool GetSecure() => secure;
	public void SetSecure(bool on) => secure = on;
	public bool IsHttpOnly() => http;
	public void SetHttpOnly(bool on) => http = on;
	public bool HasExpired() => age == 0 || age > 0 && (JavaSystem.CurrentTimeMillis() - made) / 1000 > age;
	public override bool Equals(object o) => o is HttpCookie c && string.Equals(name, c.GetName(), System.StringComparison.OrdinalIgnoreCase) && string.Equals(domain, c.domain, System.StringComparison.OrdinalIgnoreCase) && path == c.path;
	public override int GetHashCode() => name.ToLowerInvariant().GetHashCode() + (domain?.ToLowerInvariant().GetHashCode() ?? 0) + (path?.GetHashCode() ?? 0);
	public override string ToString() => name + "=" + value;
}

public interface TrustManager { }
public interface KeyManager { }
public class X509Certificate(System.Security.Cryptography.X509Certificates.X509Certificate2 of) : Certificate {
	public System.Security.Cryptography.X509Certificates.X509Certificate2 Net => of;
	public override byte[] GetEncoded() => of.RawData;
	private sealed class Encoded(System.Security.Cryptography.X509Certificates.PublicKey of) : PublicKey {
		public string GetAlgorithm() => of.Oid.FriendlyName;
		public string GetFormat() => "X.509";
		public byte[] GetEncoded() => of.ExportSubjectPublicKeyInfo();
	}
	public override PublicKey GetPublicKey() => new Encoded(of.PublicKey);
}
public interface X509TrustManager : TrustManager { X509Certificate[] GetAcceptedIssuers(); void CheckClientTrusted(X509Certificate[] certs, string type); void CheckServerTrusted(X509Certificate[] certs, string type); }
public interface SSLSession { }
public interface HostnameVerifier { bool Verify(string host, SSLSession s); }
public sealed class HostnameVerifierLambda(System.Func<string, SSLSession, bool> body) : HostnameVerifier { public bool Verify(string h, SSLSession s) => body(h, s); }
public class SSLContext {
	private TrustManager[] trust;
	public static SSLContext GetInstance(string name) => new();
	public virtual void Init(KeyManager[] keys, TrustManager[] trust, SecureRandom random) => this.trust = trust;
	public virtual SSLSocketFactory GetSocketFactory() => new NetSocketFactory(trust);
}
/// <summary>Carries who is trusted; the connection itself is made by .NET.</summary>
internal sealed class NetSocketFactory(TrustManager[] trust) : SSLSocketFactory {
	internal readonly TrustManager[] trust = trust;
	public override string[] GetDefaultCipherSuites() => System.Array.Empty<string>();
	public override string[] GetSupportedCipherSuites() => System.Array.Empty<string>();
	public override Socket CreateSocket(Socket s, string host, int port, bool close) => throw new System.NotSupportedException();
	public override Socket CreateSocket(string host, int port) => throw new System.NotSupportedException();
	public override Socket CreateSocket(InetAddress host, int port) => throw new System.NotSupportedException();
	public override Socket CreateSocket(string host, int port, InetAddress local, int localPort) => throw new System.NotSupportedException();
	public override Socket CreateSocket(InetAddress host, int port, InetAddress local, int localPort) => throw new System.NotSupportedException();
}
public abstract class SocketFactory {
	public virtual Socket CreateSocket() => throw new SocketException("Unconnected sockets not implemented");
	public abstract Socket CreateSocket(string host, int port);
	public abstract Socket CreateSocket(InetAddress host, int port);
	public abstract Socket CreateSocket(string host, int port, InetAddress local, int localPort);
	public abstract Socket CreateSocket(InetAddress host, int port, InetAddress local, int localPort);
}
public abstract class SSLSocketFactory : SocketFactory {
	public abstract string[] GetDefaultCipherSuites();
	public abstract string[] GetSupportedCipherSuites();
	public abstract Socket CreateSocket(Socket s, string host, int port, bool close);
}
public abstract class SSLSocket : Socket { public abstract string[] GetEnabledProtocols(); public abstract string[] GetSupportedProtocols(); public abstract void SetEnabledProtocols(string[] all); }

public abstract class URLConnection(URL url) {
	public virtual URL GetURL() => url;
	public abstract void Connect();
	public abstract InputStream GetInputStream();
	public abstract OutputStream GetOutputStream();
	public abstract string GetHeaderField(string name);
	public abstract Map<string, List<string>> GetHeaderFields();
	public abstract void SetRequestProperty(string name, string value);
	public abstract void SetConnectTimeout(int millis);
	public abstract void SetReadTimeout(int millis);
	public virtual void SetDoOutput(bool on) { }
	public virtual void SetUseCaches(bool on) { }
	public virtual string GetContentType() => GetHeaderField("Content-Type");
	public virtual int GetContentLength() => int.TryParse(GetHeaderField("Content-Length"), out int n) ? n : -1;
}
/// <summary>A request with HttpClient. It goes out when the answer is asked for, or with the first byte if it is sent in parts.</summary>
public class HttpURLConnection(URL url, Proxy proxy) : URLConnection(url) {
	public const int HTTP_OK = 200, HTTP_CREATED = 201, HTTP_NOT_AUTHORITATIVE = 203, HTTP_MOVED_PERM = 301, HTTP_MOVED_TEMP = 302, HTTP_SEE_OTHER = 303, HTTP_UNAUTHORIZED = 401, HTTP_FORBIDDEN = 403, HTTP_NOT_FOUND = 404, HTTP_PROXY_AUTH = 407;
	private static readonly System.Collections.Concurrent.ConcurrentDictionary<(bool, bool, System.Net.IWebProxy), HttpClient> clients = new();
	private sealed class Body(PipedInputStream from) : HttpContent {
		protected override async System.Threading.Tasks.Task SerializeToStreamAsync(System.IO.Stream to, System.Net.TransportContext c) {
			byte[] b = new byte[65536];
			for (int n; (n = await System.Threading.Tasks.Task.Run(() => from.Read(b, 0, b.Length))) > 0; ) {
				await to.WriteAsync(new System.ReadOnlyMemory<byte>(b, 0, n));
				await to.FlushAsync();
			}
		}
		protected override bool TryComputeLength(out long n) { n = 0; return false; }
	}
	private readonly System.Collections.Generic.List<(string, string)> headers = new();
	private readonly System.Threading.CancellationTokenSource stop = new();
	private string method = "GET";
	private bool follow = true, parts;
	private int connect, read;
	private ByteArrayOutputStream whole;
	private System.Threading.Tasks.Task<HttpResponseMessage> sent;
	private HttpResponseMessage answer;
	private protected bool trustAll;
	private protected virtual bool TrustAll => false;

	private HttpClient Client() => clients.GetOrAdd((follow, TrustAll, proxy?.of), k => {
		SocketsHttpHandler h = new() { AllowAutoRedirect = k.Item1, UseCookies = false, UseProxy = proxy != Proxy.NO_PROXY, PooledConnectionLifetime = System.TimeSpan.FromMinutes(5) };
		if (k.Item3 != null) h.Proxy = k.Item3;
		if (k.Item2) h.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
		return new(h) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
	});
	private void Send(HttpContent body) {
		HttpRequestMessage m = new(new HttpMethod(method), GetURL().ToString()) { Content = body };
		foreach ((string name, string value) in headers) {
			if (name.Equals("Content-Length", System.StringComparison.OrdinalIgnoreCase) || name.Equals("Transfer-Encoding", System.StringComparison.OrdinalIgnoreCase)) continue;
			if (!m.Headers.TryAddWithoutValidation(name, value)) body?.Headers.TryAddWithoutValidation(name, value);
		}
		sent = System.Threading.Tasks.Task.Run(() => Client().SendAsync(m, HttpCompletionOption.ResponseHeadersRead, stop.Token));
	}
	private HttpResponseMessage Answer() {
		if (answer != null) return answer;
		if (sent == null) Send(whole == null ? null : new ByteArrayContent(whole.ToByteArray()));
		try {
			int limit = read > 0 ? connect + read : System.Threading.Timeout.Infinite;
			if (!sent.Wait(limit)) {
				stop.Cancel();
				throw new SocketTimeoutException("Read timed out");
			}
			return answer = sent.Result;
		} catch (System.AggregateException e) {
			System.Exception inner = e.InnerException, root = inner.GetBaseException();
			throw root switch {
				System.Net.Sockets.SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } => new UnknownHostException(GetURL().GetHost()),
				System.Net.Sockets.SocketException s => new ConnectException(s.Message),
				System.Security.Authentication.AuthenticationException a => new SSLHandshakeException(a.Message),
				_ => new System.IO.IOException(inner.Message, inner)
			};
		}
	}
	public override void Connect() { }
	public virtual void SetRequestMethod(string m) => method = m;
	public virtual string GetRequestMethod() => method;
	public virtual void SetInstanceFollowRedirects(bool on) => follow = on;
	public virtual void SetFixedLengthStreamingMode(int n) { }
	public virtual void SetChunkedStreamingMode(int n) => parts = true;
	public virtual bool UsingProxy() => proxy?.of?.GetProxy(new System.Uri(GetURL().ToString())) is { } p && p.Host != GetURL().GetHost();
	public virtual int GetResponseCode() => (int)Answer().StatusCode;
	public virtual string GetResponseMessage() => Answer().ReasonPhrase;
	public virtual void Disconnect() => answer?.Dispose();
	public override void SetConnectTimeout(int millis) => connect = millis;
	public override void SetReadTimeout(int millis) => read = millis;
	public override void SetRequestProperty(string name, string value) {
		headers.RemoveAll(h => h.Item1.Equals(name, System.StringComparison.OrdinalIgnoreCase));
		headers.Add((name, value));
	}
	public override OutputStream GetOutputStream() {
		if (method == "GET") method = "POST";
		if (!parts) return whole ??= new ByteArrayOutputStream();
		PipedInputStream pipe = new(65536);
		Send(new Body(pipe));
		sent.ContinueWith(_ => pipe.Close());
		return new PipedOutputStream(pipe);
	}
	public override InputStream GetInputStream() {
		int code = GetResponseCode();
		if (code == HTTP_NOT_FOUND) throw new System.IO.FileNotFoundException(GetURL().ToString());
		if (code >= 400) throw new System.IO.IOException("Server returned HTTP response code: " + code + " for URL: " + GetURL());
		System.IO.Stream s = answer.Content.ReadAsStream();
		return new NetInputStream(read > 0 ? new Timed(s, read) : s);
	}
	private sealed class Timed(System.IO.Stream of, int millis) : System.IO.Stream {
		public override bool CanRead => true;
		public override bool CanWrite => false;
		public override bool CanSeek => false;
		public override long Length => throw new System.NotSupportedException();
		public override long Position { get => throw new System.NotSupportedException(); set => throw new System.NotSupportedException(); }
		public override int Read(byte[] b, int off, int len) {
			using System.Threading.CancellationTokenSource c = new(millis);
			try {
				return of.ReadAsync(b, off, len, c.Token).GetAwaiter().GetResult();
			} catch (System.OperationCanceledException) {
				throw new SocketTimeoutException("Read timed out");
			}
		}
		public override void Write(byte[] b, int off, int len) => throw new System.NotSupportedException();
		public override void Flush() { }
		public override long Seek(long n, System.IO.SeekOrigin from) => throw new System.NotSupportedException();
		public override void SetLength(long n) => throw new System.NotSupportedException();
		protected override void Dispose(bool all) => of.Dispose();
	}
	private System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.IEnumerable<string>>> Fields() => Answer().Headers.Concat(answer.Content.Headers);
	public override string GetHeaderField(string name) => Fields().FirstOrDefault(h => h.Key.Equals(name, System.StringComparison.OrdinalIgnoreCase)).Value?.LastOrDefault();
	public override Map<string, List<string>> GetHeaderFields() {
		HashMap<string, List<string>> all = new();
		foreach (var h in Fields()) all.Put(h.Key, new ArrayList<string>(h.Value));
		return all;
	}
}
public class HttpsURLConnection(URL url, Proxy proxy) : HttpURLConnection(url, proxy) {
	private protected override bool TrustAll => trustAll;
	public virtual void SetHostnameVerifier(HostnameVerifier v) => trustAll = v.Verify(GetURL().GetHost(), null);
	public virtual void SetSSLSocketFactory(SSLSocketFactory f) { }
}

public sealed class Inet4Address(System.Net.IPAddress of, string name) : InetAddress(of, name) { }
public sealed class NetworkInterface(System.Net.NetworkInformation.NetworkInterface of) {
	private sealed class All<E>(System.Collections.Generic.IEnumerator<E> all) : Enumeration<E> {
		private bool has = all.MoveNext();
		public bool HasMoreElements() => has;
		public E NextElement() {
			if (!has) throw new NoSuchElementException();
			E e = all.Current;
			has = all.MoveNext();
			return e;
		}
	}
	public static Enumeration<NetworkInterface> GetNetworkInterfaces() => new All<NetworkInterface>(System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Select(i => new NetworkInterface(i)).GetEnumerator());
	public Enumeration<InetAddress> GetInetAddresses() => new All<InetAddress>(of.GetIPProperties().UnicastAddresses.Select(a => InetAddress.Make(a.Address, a.Address.ToString())).GetEnumerator());
	public string GetName() => of.Name;
}
public class InetAddress(System.Net.IPAddress of, string name) {
	internal readonly System.Net.IPAddress of = of;
	internal static InetAddress Make(System.Net.IPAddress a, string name) => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? new Inet4Address(a, name) : new InetAddress(a, name);
	public static InetAddress GetByAddress(byte[] address) => Make(new(address), new System.Net.IPAddress(address).ToString());
	public static InetAddress[] GetAllByName(string host) {
		try {
			return System.Net.IPAddress.TryParse(host, out var one) ? [Make(one, host)] : System.Net.Dns.GetHostAddresses(host).Select(a => Make(a, host)).ToArray();
		} catch (System.Net.Sockets.SocketException) {
			throw new UnknownHostException(host);
		}
	}
	public virtual byte[] GetAddress() => of.GetAddressBytes();
	private byte[] Bytes => of.GetAddressBytes();
	private bool IsFour => of.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
	public virtual bool IsAnyLocalAddress() => of.Equals(System.Net.IPAddress.Any) || of.Equals(System.Net.IPAddress.IPv6Any);
	public virtual bool IsLoopbackAddress() => System.Net.IPAddress.IsLoopback(of);
	public virtual bool IsLinkLocalAddress() => IsFour ? Bytes[0] == 169 && Bytes[1] == 254 : of.IsIPv6LinkLocal;
	public virtual bool IsMulticastAddress() => IsFour ? (Bytes[0] & 0xf0) == 0xe0 : of.IsIPv6Multicast;
	public static InetAddress GetByName(string host) {
		try {
			return Make(System.Net.IPAddress.TryParse(host, out var a) ? a : System.Net.Dns.GetHostAddresses(host)[0], host);
		} catch (System.Net.Sockets.SocketException) {
			throw new UnknownHostException(host);
		}
	}
	public static InetAddress GetLocalHost() => Make(System.Net.IPAddress.Loopback, System.Net.Dns.GetHostName());
	public static InetAddress GetLoopbackAddress() => Make(System.Net.IPAddress.Loopback, "localhost");
	public virtual string GetHostName() => name;
	public virtual string GetHostAddress() => of.ToString();
	public virtual string GetCanonicalHostName() {
		try {
			return System.Net.Dns.GetHostEntry(of.Equals(System.Net.IPAddress.Loopback) ? name : of.ToString()).HostName;
		} catch (System.Net.Sockets.SocketException) {
			return name;
		}
	}
	public override bool Equals(object o) => o is InetAddress a && a.of.Equals(of);
	public override int GetHashCode() => of.GetHashCode();
	public override string ToString() => name + "/" + of;
}
public abstract class SocketAddress { }
public class InetSocketAddress(InetAddress given, int port) : SocketAddress {
	private readonly InetAddress address = given ?? new Inet4Address(System.Net.IPAddress.Any, "0.0.0.0");
	private readonly string unknown;
	public InetSocketAddress(int port) : this((InetAddress)null, port) { }
	public InetSocketAddress(string host, int port) : this(Find(host), port) {
		if (address == nowhere) (address, unknown) = (null, host);
	}
	private static readonly InetAddress nowhere = new(System.Net.IPAddress.None, "");
	private static InetAddress Find(string host) {
		try {
			return InetAddress.GetByName(host);
		} catch (UnknownHostException) {
			return nowhere;
		}
	}
	/// <summary>A host that was not found keeps its name, for a proxy that may know it.</summary>
	public virtual bool IsUnresolved() => address == null;
	public virtual string GetHostString() => unknown ?? address.GetHostName();
	internal InetSocketAddress(System.Net.IPEndPoint p) : this(Plain(p.Address), p.Port) { }
	/// <summary>The sockets of .NET speak both versions of IP, and then name an address of version 4 inside one of version 6.</summary>
	private static InetAddress Plain(System.Net.IPAddress a) => a.Equals(System.Net.IPAddress.IPv6Any) ? null : a.IsIPv4MappedToIPv6 ? InetAddress.Make(a.MapToIPv4(), a.MapToIPv4().ToString()) : InetAddress.Make(a, a.ToString());
	public virtual InetAddress GetAddress() => address;
	public virtual int GetPort() => port;
	public virtual string GetHostName() => GetHostString();
	internal System.Net.IPEndPoint Net => new(address.of, port);
	public override bool Equals(object o) => o is InetSocketAddress a && a.GetPort() == port && Equals(a.address, address) && a.unknown == unknown;
	public override int GetHashCode() => (address?.GetHashCode() ?? unknown.GetHashCode()) + port;
	public override string ToString() => (address?.ToString() ?? unknown + "/<unresolved>") + ":" + port;
}
public class Socket : Closeable {
	private readonly System.Net.Sockets.Socket of;
	public Socket() => of = new(SocketType.Stream, ProtocolType.Tcp);
	internal Socket(System.Net.Sockets.Socket of) => this.of = of;
	public virtual void Bind(SocketAddress a) => of.Bind(((InetSocketAddress)a).Net);
	public virtual void Connect(SocketAddress a, int millis) {
		try {
			if (!of.ConnectAsync(((InetSocketAddress)a).Net).Wait(millis > 0 ? millis : System.Threading.Timeout.Infinite)) throw new SocketTimeoutException("connect timed out");
		} catch (System.AggregateException e) {
			throw new ConnectException(e.InnerException.Message);
		}
	}
	/// <summary>To close one of the two streams closes the socket.</summary>
	private NetworkStream Streams() {
		try {
			return new(of, true);
		} catch (System.Exception e) when (e is System.IO.IOException or System.ObjectDisposedException) {
			throw new SocketException(e.Message);
		}
	}
	public virtual InputStream GetInputStream() => new NetInputStream(Streams());
	public virtual OutputStream GetOutputStream() => new NetOutputStream(Streams());
	public virtual SocketAddress GetRemoteSocketAddress() => new InetSocketAddress((System.Net.IPEndPoint)of.RemoteEndPoint);
	public virtual InetAddress GetInetAddress() => new InetSocketAddress((System.Net.IPEndPoint)of.RemoteEndPoint).GetAddress();
	public virtual void SetSoTimeout(int millis) => of.ReceiveTimeout = millis;
	public virtual void Close() => of.Dispose();
}
public class ServerSocket : Closeable {
	private readonly System.Net.Sockets.Socket of = new(SocketType.Stream, ProtocolType.Tcp);
	public virtual void SetReuseAddress(bool on) => of.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, on);
	public virtual void Bind(SocketAddress a, int waiting) {
		System.Net.IPEndPoint at = ((InetSocketAddress)a).Net;
		try {
			of.Bind(at.Address.Equals(System.Net.IPAddress.Any) && of.AddressFamily == AddressFamily.InterNetworkV6 ? new(System.Net.IPAddress.IPv6Any, at.Port) : at);
			of.Listen(waiting);
		} catch (System.Net.Sockets.SocketException e) {
			throw new BindException(e.Message);
		}
	}
	public virtual SocketAddress GetLocalSocketAddress() => new InetSocketAddress((System.Net.IPEndPoint)of.LocalEndPoint);
	public virtual Socket Accept() {
		try {
			return new(of.AcceptAsync().GetAwaiter().GetResult()); // Accept() goes on waiting after Close() on some systems.
		} catch (System.Exception e) when (e is System.Net.Sockets.SocketException or System.ObjectDisposedException) {
			throw new SocketException(e.Message);
		}
	}
	public virtual void Close() => of.Dispose();
}

// Kerberos is not there: whoever asks for it gets an exception, and JGit goes on with the next way to sign in.
public class GSSException : System.Exception { public GSSException() : base("GSS-API is not available") { } }
public sealed class Oid(string text) { public override string ToString() => text; }
public abstract class GSSCredential { }
public abstract class GSSName { public static readonly Oid NT_HOSTBASED_SERVICE = new("1.2.840.113554.1.2.1.4"); }
public abstract class GSSContext { public const int DEFAULT_LIFETIME = 0; public abstract void RequestCredDeleg(bool on); public abstract byte[] InitSecContext(byte[] b, int off, int len); }
public class GSSManager {
	private static readonly GSSManager none = new();
	public static GSSManager GetInstance() => none;
	public virtual GSSName CreateName(string name, Oid type) => throw new GSSException();
	public virtual GSSContext CreateContext(GSSName peer, Oid mech, GSSCredential c, int lifetime) => throw new GSSException();
}
