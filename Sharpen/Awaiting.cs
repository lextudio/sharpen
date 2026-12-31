using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Sharpen;

/// <summary>Lets "await" wait for a future of a converted library, which tells a listener when it is done.</summary>
public static class Awaiting {
	/// <param name="listen">Adds a listener to the future, which calls what it is given once the future is done.</param>
	/// <param name="result">What "await" gives for the finished future; what it throws, "await" throws.</param>
	public static TaskAwaiter<R> Of<F, R>(Action<Action<F>> listen, Func<F, R> result) {
		// Not on the thread that completes the future: that is often the one that reads the network.
		TaskCompletionSource<R> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
		listen(future => {
			try {
				done.TrySetResult(result(future));
			} catch (Exception e) {
				done.TrySetException(e);
			}
		});
		return done.Task.GetAwaiter();
	}
}

public static class Futures {
	/// <summary>"await" gives the value of a future; it throws what the work has thrown, not the exception that Java wraps it in.</summary>
	public static TaskAwaiter<V> GetAwaiter<V>(this Future<V> future) => Task.Run(() => {
		try {
			return future.Get();
		} catch (ExecutionException e) when (e.InnerException != null) {
			System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.InnerException);
			throw;
		}
	}).GetAwaiter();
}
