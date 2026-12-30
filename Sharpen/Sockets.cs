using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;

// The asynchronous sockets of java.nio.channels.
namespace Sharpen;

public interface CompletionHandler<in V, in A> { void Completed(V result, A attachment); void Failed(System.Exception e, A attachment); }
public abstract class SocketOption { public abstract string Name(); public abstract System.Type Type(); public override string ToString() => Name(); }
public class SocketOption<T>(string name) : SocketOption { public override string Name() => name; public override System.Type Type() => System.Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T); }
public static class StandardSocketOptions {
	public static readonly SocketOption<bool?> SO_KEEPALIVE = new("SO_KEEPALIVE"), SO_REUSEADDR = new("SO_REUSEADDR"), TCP_NODELAY = new("TCP_NODELAY");
	public static readonly SocketOption<int?> SO_LINGER = new("SO_LINGER"), SO_RCVBUF = new("SO_RCVBUF"), SO_SNDBUF = new("SO_SNDBUF");
}
public interface NetworkChannel : Channel {
	NetworkChannel Bind(SocketAddress a);
	SocketAddress GetLocalAddress();
	NetworkChannel SetOption<T>(SocketOption<T> option, T value);
	Set<object> SupportedOptions();
}
public interface AsynchronousChannel : Channel { }

/// <summary>Where the handlers run.</summary>
public sealed class AsynchronousChannelGroup {
	private readonly ExecutorService on;
	private readonly System.Collections.Concurrent.ConcurrentDictionary<object, AsynchronousChannel> open = new();
	private volatile bool ended;
	private AsynchronousChannelGroup(ExecutorService on) => this.on = on;
	public static AsynchronousChannelGroup WithThreadPool(ExecutorService on) => new(on);
	internal void Add(AsynchronousChannel c) {
		if (ended) throw new ShutdownChannelGroupException();
		open[c] = c;
	}
	internal void Remove(AsynchronousChannel c) => open.TryRemove(c, out _);
	internal void Run(System.Action body) {
		try {
			on.Execute(new RunnableLambda(body));
		} catch (System.Exception e) when (e is RejectedExecutionException or System.InvalidOperationException) {
			// The executor has ended; the handler still has to hear of it.
			Task.Run(body);
		}
	}
	public bool IsShutdown() => ended;
	public void ShutdownNow() {
		ended = true;
		foreach (AsynchronousChannel c in open.Values) c.Close();
		on.Shutdown();
	}
	public bool AwaitTermination(long time, TimeUnit unit) => on.AwaitTermination(time, unit);
}
public class ShutdownChannelGroupException : System.InvalidOperationException { }
public class ClosedChannelException : System.IO.IOException { }
public class AsynchronousCloseException : ClosedChannelException { }
public class NonReadableChannelException : System.InvalidOperationException { }
public class NonWritableChannelException : System.InvalidOperationException { }
public class UnsupportedAddressTypeException : System.ArgumentException { }
public class InterruptedByTimeoutException : System.IO.IOException { }

public abstract class AsynchronousNetworkChannel : AsynchronousChannel, NetworkChannel {
	internal readonly System.Net.Sockets.Socket of;
	internal readonly AsynchronousChannelGroup group;
	private int closed;
	private protected AsynchronousNetworkChannel(System.Net.Sockets.Socket of, AsynchronousChannelGroup group) {
		(this.of, this.group) = (of, group);
		group.Add(this);
	}
	private protected static System.Net.Sockets.Socket New() {
		if (System.Net.Sockets.Socket.OSSupportsIPv6) return new(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp) { DualMode = true };
		return new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
	}
	public bool IsOpen() => System.Threading.Volatile.Read(ref closed) == 0;
	public void Close() {
		if (System.Threading.Interlocked.Exchange(ref closed, 1) != 0) return;
		group.Remove(this);
		of.Dispose();
	}
	private protected static System.Net.IPEndPoint Address(SocketAddress a, System.Net.Sockets.Socket of) {
		if (a == null) return new(of.AddressFamily == AddressFamily.InterNetworkV6 ? System.Net.IPAddress.IPv6Any : System.Net.IPAddress.Any, 0);
		if (a is not InetSocketAddress i) throw new UnsupportedAddressTypeException();
		if (i.IsUnresolved()) throw new UnresolvedAddressException();
		System.Net.IPEndPoint p = i.Net;
		if (of.AddressFamily == AddressFamily.InterNetworkV6 && p.Address.AddressFamily == AddressFamily.InterNetwork) p = new(p.Address.Equals(System.Net.IPAddress.Any) ? System.Net.IPAddress.IPv6Any : p.Address.MapToIPv6(), p.Port);
		return p;
	}
	NetworkChannel NetworkChannel.Bind(SocketAddress a) { BindTo(a); return this; }
	private protected void BindTo(SocketAddress a) {
		try {
			of.Bind(Address(a, of));
		} catch (System.Net.Sockets.SocketException e) {
			throw e.SocketErrorCode == SocketError.AddressAlreadyInUse ? new BindException(e.Message) : new SocketException(e.Message);
		}
	}
	private protected static SocketAddress Seen(System.Net.EndPoint p) => p is System.Net.IPEndPoint i ? new InetSocketAddress(i) : null;
	public virtual SocketAddress GetLocalAddress() => IsOpen() ? Seen(of.LocalEndPoint) : throw new ClosedChannelException();
	public abstract Set<object> SupportedOptions();
	public NetworkChannel SetOption<T>(SocketOption<T> option, T value) {
		if (!IsOpen()) throw new ClosedChannelException();
		try {
			switch (option.Name()) {
				case "SO_KEEPALIVE": of.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, (bool)(object)value); break;
				case "SO_REUSEADDR": if (!System.OperatingSystem.IsWindows()) of.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, (bool)(object)value); break;
				case "TCP_NODELAY": of.NoDelay = (bool)(object)value; break;
				case "SO_LINGER": of.LingerState = new((int)(object)value >= 0, System.Math.Max(0, (int)(object)value)); break;
				case "SO_RCVBUF": of.ReceiveBufferSize = (int)(object)value; break;
				case "SO_SNDBUF": of.SendBufferSize = (int)(object)value; break;
				default: throw new System.NotSupportedException(option.Name());
			}
		} catch (System.Net.Sockets.SocketException e) {
			throw new SocketException(e.Message);
		}
		return this;
	}
	private protected System.Exception Seen(System.Exception e) => !IsOpen() ? new AsynchronousCloseException() : e switch {
		System.Net.Sockets.SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.TimedOut } => new ConnectException(e.Message),
		System.Net.Sockets.SocketException => new SocketException(e.Message),
		System.OperationCanceledException => new InterruptedByTimeoutException(),
		_ => e
	};
	/// <summary>Waits for the work, then tells the handler on a thread of the group.</summary>
	private protected async void Tell<V, A>(System.Func<ValueTask<V>> work, A attachment, CompletionHandler<V, A> handler) {
		V made;
		try {
			made = await work().ConfigureAwait(false);
		} catch (System.Exception e) {
			System.Exception seen = Seen(e);
			group.Run(() => handler.Failed(seen, attachment));
			return;
		}
		group.Run(() => handler.Completed(made, attachment));
	}
}
public class UnresolvedAddressException : System.ArgumentException { }
public sealed class AsynchronousServerSocketChannel : AsynchronousNetworkChannel {
	private static readonly Set<object> options = Collections.UnmodifiableSet(new HashSet<object>(Arrays.AsList<object>(StandardSocketOptions.SO_RCVBUF, StandardSocketOptions.SO_REUSEADDR)));
	private AsynchronousServerSocketChannel(AsynchronousChannelGroup group) : base(New(), group) { }
	public static AsynchronousServerSocketChannel Open(AsynchronousChannelGroup group) => new(group);
	public AsynchronousServerSocketChannel Bind(SocketAddress a, int backlog) {
		BindTo(a);
		of.Listen(backlog > 0 ? backlog : 50);
		return this;
	}
	public override Set<object> SupportedOptions() => options;
	public void Accept<A>(A attachment, CompletionHandler<AsynchronousSocketChannel, A> handler) => Tell(async () => new AsynchronousSocketChannel(await of.AcceptAsync().ConfigureAwait(false), group), attachment, handler);
}
public sealed class AsynchronousSocketChannel : AsynchronousNetworkChannel {
	private static readonly Set<object> options = Collections.UnmodifiableSet(new HashSet<object>(Arrays.AsList<object>(StandardSocketOptions.SO_RCVBUF, StandardSocketOptions.SO_SNDBUF, StandardSocketOptions.SO_REUSEADDR, StandardSocketOptions.SO_KEEPALIVE, StandardSocketOptions.TCP_NODELAY)));
	internal AsynchronousSocketChannel(System.Net.Sockets.Socket of, AsynchronousChannelGroup group) : base(of, group) { }
	public static AsynchronousSocketChannel Open(AsynchronousChannelGroup group) => new(New(), group);
	public AsynchronousSocketChannel Bind(SocketAddress a) { BindTo(a); return this; }
	public override Set<object> SupportedOptions() => options;
	public SocketAddress GetRemoteAddress() => IsOpen() ? Seen(of.RemoteEndPoint) : throw new ClosedChannelException();
	public Future<object> Connect(SocketAddress a) {
		System.Net.IPEndPoint to = Address(a, of);
		return new CompletableFuture<object>(Go(to));
	}
	private async Task<object> Go(System.Net.IPEndPoint to) {
		await of.ConnectAsync(to).ConfigureAwait(false);
		return null;
	}
	public void Connect<A>(SocketAddress a, A attachment, CompletionHandler<object, A> handler) {
		System.Net.IPEndPoint to = Address(a, of);
		Tell<object, A>(async () => { await of.ConnectAsync(to).ConfigureAwait(false); return null; }, attachment, handler);
	}
	private static async ValueTask<int?> Within(System.Func<System.Threading.CancellationToken, ValueTask<int>> work, long time, TimeUnit unit) {
		if (time <= 0) return await work(default).ConfigureAwait(false);
		using System.Threading.CancellationTokenSource limit = new(System.TimeSpan.FromMilliseconds(System.Math.Clamp(unit.ToMillis(time), 1, int.MaxValue)));
		return await work(limit.Token).ConfigureAwait(false);
	}
	public void Read<A>(ByteBuffer into, long time, TimeUnit unit, A attachment, CompletionHandler<int?, A> handler) => Tell(() => Within(async t => {
		int n = await of.ReceiveAsync(new System.Memory<byte>(into.Array(), into.ArrayOffset() + into.Position(), into.Remaining()), SocketFlags.None, t).ConfigureAwait(false);
		into.Position(into.Position() + n);
		return n == 0 ? -1 : n;
	}, time, unit), attachment, handler);
	public void Write<A>(ByteBuffer from, long time, TimeUnit unit, A attachment, CompletionHandler<int?, A> handler) => Tell(() => Within(async t => {
		int n = await of.SendAsync(new System.ReadOnlyMemory<byte>(from.Array(), from.ArrayOffset() + from.Position(), from.Remaining()), SocketFlags.None, t).ConfigureAwait(false);
		from.Position(from.Position() + n);
		return n;
	}, time, unit), attachment, handler);
	private AsynchronousSocketChannel Shutdown(SocketShutdown how) {
		if (!IsOpen()) throw new ClosedChannelException();
		try {
			of.Shutdown(how);
		} catch (System.Net.Sockets.SocketException e) {
			throw new SocketException(e.Message);
		}
		return this;
	}
	public AsynchronousSocketChannel ShutdownInput() => Shutdown(SocketShutdown.Receive);
	public AsynchronousSocketChannel ShutdownOutput() => Shutdown(SocketShutdown.Send);
}
