using System.Threading;
using System.Threading.Tasks;

namespace Sharpen;

/// <summary>wait and notify of Java, for the object that is locked.</summary>
public static class Monitors {
	public static void Wait(object o) => Monitor.Wait(o);
	public static void Wait(object o, long millis) => Monitor.Wait(o, millis == 0 ? Timeout.Infinite : (int)System.Math.Min(millis, int.MaxValue));
	public static void Notify(object o) => Monitor.Pulse(o);
	public static void NotifyAll(object o) => Monitor.PulseAll(o);
}

public class ThreadGroup(string name) { public string GetName() => name; public int Enumerate(Thread[] into) => 0; }

public class Thread : Runnable {
	public interface UncaughtExceptionHandler { void UncaughtException(Thread t, System.Exception e); }
	public sealed class UncaughtExceptionHandlerLambda(System.Action<Thread, System.Exception> body) : UncaughtExceptionHandler { public void UncaughtException(Thread t, System.Exception e) => body(t, e); }

	[System.ThreadStatic] private static Thread current;
	private readonly System.Threading.Thread thread;
	private readonly Runnable body;
	private UncaughtExceptionHandler handler;
	private ClassLoader loader = new();
	private volatile bool interrupted;

	public Thread() => thread = new(Start_);
	public Thread(Runnable body) : this() => this.body = body;
	public Thread(Runnable body, string name) : this(body) => SetName(name);
	public Thread(string name) : this() => SetName(name);
	public Thread(ThreadGroup group, string name) : this() => SetName(name);
	private Thread(System.Threading.Thread thread) => this.thread = thread;

	private void Start_() {
		current = this;
		try {
			Run();
		} catch (System.Exception e) when (handler != null) {
			handler.UncaughtException(this, e);
		} catch (System.Exception e) {
			System.Console.Error.WriteLine("Exception in thread \"" + GetName() + "\" " + e);
		}
	}
	public virtual void Run() => body?.Run();
	public virtual void Start() => thread.Start();
	public virtual ThreadGroup GetThreadGroup() => new("main");
	public static Thread CurrentThread() => current ??= new Thread(System.Threading.Thread.CurrentThread);
	public static void Sleep(long millis) => System.Threading.Thread.Sleep((int)millis);
	public static void Sleep(long millis, int nanos) => System.Threading.Thread.Sleep((int)millis + (nanos > 0 ? 1 : 0));
	/// <summary>Asks whether the thread was interrupted, and forgets it.</summary>
	public static bool Interrupted() {
		Thread t = CurrentThread();
		if (!t.interrupted) return false;
		t.interrupted = false;
		try {
			System.Threading.Thread.Sleep(0);
		} catch (ThreadInterruptedException) { }
		return true;
	}
	public virtual void Interrupt() {
		interrupted = true;
		thread.Interrupt();
	}
	public virtual bool IsInterrupted() => interrupted;
	public bool IsAlive() => thread.IsAlive;
	public void Join() => thread.Join();
	public void Join(long millis) {
		if (millis == 0) thread.Join();
		else thread.Join((int)millis);
	}
	public string GetName() => thread.Name ?? "Thread-" + thread.ManagedThreadId;
	public void SetName(string name) => thread.Name = name;
	public void SetDaemon(bool on) => thread.IsBackground = on;
	public void SetPriority(int priority) { }
	public void SetUncaughtExceptionHandler(UncaughtExceptionHandler h) => handler = h;
	public ClassLoader GetContextClassLoader() => loader;
	public void SetContextClassLoader(ClassLoader l) => loader = l;
}

public class ThreadLocal<T> {
	private readonly System.Threading.ThreadLocal<T> local;
	public ThreadLocal() => local = new(() => InitialValue());
	protected internal virtual T InitialValue() => default;
	public virtual T Get() => local.Value;
	public virtual void Set(T value) => local.Value = value;
	public virtual void Remove() => local.Value = InitialValue();
}
public static class ThreadLocal {
	private sealed class With<T>(Supplier<T> supply) : ThreadLocal<T> { protected internal override T InitialValue() => supply.Get(); }
	public static ThreadLocal<T> WithInitial<T>(Supplier<T> supply) => new With<T>(supply);
}
public class InheritableThreadLocal<T> : ThreadLocal<T> {
	private readonly AsyncLocal<T> local = new();
	public override T Get() => local.Value;
	public override void Set(T value) => local.Value = value;
	public override void Remove() => local.Value = default;
}

public class AtomicBoolean(bool value) {
	private int now = value ? 1 : 0;
	public AtomicBoolean() : this(false) { }
	public bool Get() => Volatile.Read(ref now) != 0;
	public void Set(bool value) => Volatile.Write(ref now, value ? 1 : 0);
	public bool GetAndSet(bool value) => Interlocked.Exchange(ref now, value ? 1 : 0) != 0;
	public bool CompareAndSet(bool before, bool after) => Interlocked.CompareExchange(ref now, after ? 1 : 0, before ? 1 : 0) == (before ? 1 : 0);
}
public class AtomicInteger(int value) {
	private int now = value;
	public AtomicInteger() : this(0) { }
	public int Get() => Volatile.Read(ref now);
	public void Set(int value) => Volatile.Write(ref now, value);
	public int AddAndGet(int n) => Interlocked.Add(ref now, n);
	public int GetAndAdd(int n) => Interlocked.Add(ref now, n) - n;
	public int IncrementAndGet() => Interlocked.Increment(ref now);
	public int DecrementAndGet() => Interlocked.Decrement(ref now);
	public int GetAndIncrement() => Interlocked.Increment(ref now) - 1;
	public int GetAndDecrement() => Interlocked.Decrement(ref now) + 1;
	public int GetAndSet(int value) => Interlocked.Exchange(ref now, value);
	public bool CompareAndSet(int before, int after) => Interlocked.CompareExchange(ref now, after, before) == before;
	public int UpdateAndGet(IntUnaryOperator f) {
		while (true) {
			int before = Get(), after = f.ApplyAsInt(before);
			if (CompareAndSet(before, after)) return after;
		}
	}
	public override string ToString() => Strings.ValueOf(Get());
}
public class AtomicLong(long value) {
	private long now = value;
	public AtomicLong() : this(0) { }
	public long Get() => Volatile.Read(ref now);
	public void Set(long value) => Volatile.Write(ref now, value);
	public long AddAndGet(long n) => Interlocked.Add(ref now, n);
	public long IncrementAndGet() => Interlocked.Increment(ref now);
	public bool CompareAndSet(long before, long after) => Interlocked.CompareExchange(ref now, after, before) == before;
	public override string ToString() => Strings.ValueOf(Get());
}
public class LongAdder {
	private long now;
	public void Add(long n) => Interlocked.Add(ref now, n);
	public void Increment() => Interlocked.Increment(ref now);
	public void Decrement() => Interlocked.Decrement(ref now);
	public void Reset() => Volatile.Write(ref now, 0);
	public long Sum() => Volatile.Read(ref now);
	public long LongValue() => Sum();
	public override string ToString() => Strings.ValueOf(Sum());
}
/// <summary>Compares objects by identity. A boxed number is kept as an object, too.</summary>
public class AtomicReference<V>(V value) {
	private object now = value;
	public AtomicReference() : this(default) { }
	public V Get() => (V)Volatile.Read(ref now);
	public void Set(V value) => Volatile.Write(ref now, value);
	public V GetAndSet(V value) => (V)Interlocked.Exchange(ref now, value);
	public bool CompareAndSet(V before, V after) => ReferenceEquals(Interlocked.CompareExchange(ref now, after, before), before);
}
public class AtomicReferenceArray<E>(int length) {
	private readonly object[] all = new object[length];
	public int Length() => all.Length;
	public E Get(int i) => (E)Volatile.Read(ref all[i]);
	public void Set(int i, E e) => Volatile.Write(ref all[i], e);
	public bool CompareAndSet(int i, E before, E after) => ReferenceEquals(Interlocked.CompareExchange(ref all[i], after, before), before);
}

public interface Lock { void Lock(); bool TryLock(); void Unlock(); }
public class ReentrantLock : Lock {
	private readonly object monitor = new();
	private int count, waiting;
	public ReentrantLock() { }
	public ReentrantLock(bool fair) { }
	void Lock.Lock() => DoLock();
	public virtual void Lock() => DoLock();
	public virtual void DoLock() {
		if (!Monitor.TryEnter(monitor)) {
			Interlocked.Increment(ref waiting);
			try {
				Monitor.Enter(monitor);
			} finally {
				Interlocked.Decrement(ref waiting);
			}
		}
		count++;
	}
	public virtual int GetQueueLength() => Volatile.Read(ref waiting);
	public virtual bool HasQueuedThread(Thread t) => GetQueueLength() > 0;
	public virtual bool TryLock() {
		if (!Monitor.TryEnter(monitor)) return false;
		count++;
		return true;
	}
	public virtual void Unlock() {
		count--;
		Monitor.Exit(monitor);
	}
	public virtual bool IsLocked() => Volatile.Read(ref count) > 0;
	public virtual bool IsHeldByCurrentThread() => Monitor.IsEntered(monitor);
}
public interface ReadWriteLock { Lock ReadLock(); Lock WriteLock(); }
public class ReentrantReadWriteLock(bool fair = false) : ReadWriteLock {
	private readonly ReaderWriterLockSlim rw = new(LockRecursionPolicy.SupportsRecursion);
	public ReadLock_ ReadLock() => new(rw);
	public WriteLock_ WriteLock() => new(rw);
	Lock ReadWriteLock.ReadLock() => ReadLock();
	Lock ReadWriteLock.WriteLock() => WriteLock();
	public sealed class ReadLock_(ReaderWriterLockSlim rw) : Lock { public void Lock() => rw.EnterReadLock(); public bool TryLock() => rw.TryEnterReadLock(0); public void Unlock() => rw.ExitReadLock(); }
	public sealed class WriteLock_(ReaderWriterLockSlim rw) : Lock { public void Lock() => rw.EnterWriteLock(); public bool TryLock() => rw.TryEnterWriteLock(0); public void Unlock() => rw.ExitWriteLock(); }
}
public class Semaphore(int count) {
	private readonly SemaphoreSlim slim = new(count);
	public void Acquire() => slim.Wait();
	public bool TryAcquire() => slim.Wait(0);
	public void Release() => slim.Release();
}

public class TimeUnit : Enum {
	private readonly long nanos;
	private TimeUnit(long nanos) => this.nanos = nanos;
	public static readonly TimeUnit NANOSECONDS = Make(1, "NANOSECONDS", 0), MICROSECONDS = Make(1000, "MICROSECONDS", 1), MILLISECONDS = Make(1000000, "MILLISECONDS", 2), SECONDS = Make(1000000000, "SECONDS", 3),
		MINUTES = Make(60000000000, "MINUTES", 4), HOURS = Make(3600000000000, "HOURS", 5), DAYS = Make(86400000000000, "DAYS", 6);
	private static TimeUnit Make(long nanos, string name, int ordinal) => (TimeUnit)new TimeUnit(nanos).Init(name, ordinal);
	public static TimeUnit[] Values() => new[] { NANOSECONDS, MICROSECONDS, MILLISECONDS, SECONDS, MINUTES, HOURS, DAYS };
	public long Convert(long time, TimeUnit from) {
		System.Int128 value = (System.Int128)time * from.nanos / nanos;
		return value > long.MaxValue ? long.MaxValue : value < long.MinValue ? long.MinValue : (long)value;
	}
	public long ToNanos(long time) => NANOSECONDS.Convert(time, this);
	public long ToMicros(long time) => MICROSECONDS.Convert(time, this);
	public long ToMillis(long time) => MILLISECONDS.Convert(time, this);
	public long ToSeconds(long time) => SECONDS.Convert(time, this);
	public long ToMinutes(long time) => MINUTES.Convert(time, this);
	public long ToHours(long time) => HOURS.Convert(time, this);
	public long ToDays(long time) => DAYS.Convert(time, this);
	public void Sleep(long time) => Thread.Sleep(ToMillis(time));
	internal int Wait(long time) => (int)System.Math.Clamp(ToMillis(time), 0, int.MaxValue);
}

public class TimeoutException : System.Exception { public TimeoutException() { } public TimeoutException(string message) : base(message) { } }
public class ExecutionException(string message, System.Exception cause) : System.Exception(message, cause) { public ExecutionException(System.Exception cause) : this(Throwables.TextOf(cause), cause) { } }
public class CancellationException : System.InvalidOperationException { }
public class RejectedExecutionException : RuntimeException { }

public interface Future<out V> {
	bool Cancel(bool interrupt);
	bool IsCancelled();
	bool IsDone();
	V Get();
	V Get(long time, TimeUnit unit);
}
public interface ScheduledFuture<out V> : Future<V> { }

/// <summary>Waits as Java does: the exception of the work comes as the cause of another one.</summary>
internal static class Waiting {
	internal static V For<V>(Task<V> task, int millis) {
		try {
			if (!task.Wait(millis)) throw new TimeoutException();
			return task.Result;
		} catch (System.AggregateException e) when (e.InnerException is TaskCanceledException) {
			throw new CancellationException();
		} catch (System.AggregateException e) {
			throw new ExecutionException(e.InnerException);
		}
	}
}

public class FutureTask<V>(Callable<V> body) : Runnable, ScheduledFuture<V> {
	private readonly TaskCompletionSource<V> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private volatile Thread runner;
	private int state;
	internal bool Cancelled => done.Task.IsCanceled;
	public virtual void Run() {
		if (Interlocked.CompareExchange(ref state, 1, 0) != 0) return;
		runner = Thread.CurrentThread();
		try {
			done.TrySetResult(body.Call());
		} catch (System.Exception e) {
			done.TrySetException(e);
		} finally {
			runner = null;
		}
	}
	public virtual bool Cancel(bool interrupt) {
		if (!done.TrySetCanceled()) return false;
		if (Interlocked.CompareExchange(ref state, 2, 0) != 0 && interrupt) runner?.Interrupt();
		return true;
	}
	public virtual bool IsCancelled() => Cancelled;
	public virtual bool IsDone() => done.Task.IsCompleted;
	public virtual V Get() => Waiting.For(done.Task, Timeout.Infinite);
	public virtual V Get(long time, TimeUnit unit) => Waiting.For(done.Task, unit.Wait(time));
}

public class CompletableFuture<T> : Future<T> {
	private readonly Task<T> task;
	private readonly CancellationTokenSource cancel = new();
	internal CompletableFuture(Task<T> task) => this.task = task;
	private Task<T> Task => cancel.IsCancellationRequested && !task.IsCompleted ? System.Threading.Tasks.Task.FromCanceled<T>(cancel.Token) : task;
	public bool Cancel(bool interrupt) {
		cancel.Cancel();
		return !task.IsCompleted;
	}
	public bool IsCancelled() => Task.IsCanceled;
	public bool IsDone() => Task.IsCompleted;
	public T Get() => Waiting.For(Task, Timeout.Infinite);
	public T Get(long time, TimeUnit unit) => Waiting.For(Task, unit.Wait(time));
	public CompletableFuture<T> Exceptionally(Function<System.Exception, T> f) => new(task.ContinueWith(t => t.IsFaulted ? f.Apply(t.Exception.InnerException) : t.Result, TaskScheduler.Default));
}
public static class CompletableFuture {
	public static CompletableFuture<U> CompletedFuture<U>(U value) => new(Task.FromResult(value));
	public static CompletableFuture<U> SupplyAsync<U>(Supplier<U> supply) => new(Task.Run(supply.Get));
	public static CompletableFuture<U> SupplyAsync<U>(Supplier<U> supply, Executor on) {
		TaskCompletionSource<U> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
		on.Execute(new RunnableLambda(() => {
			try {
				done.TrySetResult(supply.Get());
			} catch (System.Exception e) {
				done.TrySetException(e);
			}
		}));
		return new(done.Task);
	}
}

public interface ThreadFactory { Thread NewThread(Runnable r); }
public sealed class ThreadFactoryLambda(System.Func<Runnable, Thread> body) : ThreadFactory { public Thread NewThread(Runnable r) => body(r); }
public interface Executor { void Execute(Runnable r); }
public sealed class ExecutorLambda(System.Action<Runnable> body) : Executor { public void Execute(Runnable r) => body(r); }
public interface ExecutorService : Executor {
	Future<T> Submit<T>(Callable<T> body);
	Future<object> Submit(Runnable body);
	void Shutdown();
	List<Runnable> ShutdownNow();
	bool IsShutdown();
	bool IsTerminated();
	bool AwaitTermination(long time, TimeUnit unit);
}
public interface ScheduledExecutorService : ExecutorService { }

/// <summary>Starts threads as work comes, up to a limit; an idle one ends after a time.</summary>
public class ThreadPoolExecutor : ExecutorService {
	private sealed record Work(Runnable Body, long Due);
	private readonly object gate = new();
	private readonly System.Collections.Generic.PriorityQueue<Work, (long, long)> waiting = new();
	private readonly System.Collections.Generic.List<Thread> threads = new();
	private readonly int core, limit, idle;
	private ThreadFactory factory;
	private int free;
	private long count;
	private bool ending;
	protected bool dropLater;

	public ThreadPoolExecutor(int core, int limit, long keep, TimeUnit unit, BlockingQueue<Runnable> queue, ThreadFactory factory) => (this.core, this.limit, idle, this.factory) = (core, queue is null ? limit : System.Math.Max(1, core), unit.Wait(keep), factory);
	public virtual void SetThreadFactory(ThreadFactory f) => factory = f;
	public virtual int PrestartAllCoreThreads() {
		lock (gate) {
			int n = 0;
			for (; threads.Count < core; n++) StartThread();
			return n;
		}
	}
	private static long Now => System.Environment.TickCount64;
	private void StartThread() {
		Thread t = factory.NewThread(new RunnableLambda(Loop)) ?? throw new RejectedExecutionException();
		threads.Add(t);
		t.Start();
	}
	private protected void Add(Runnable body, long millis) {
		lock (gate) {
			if (ending) throw new RejectedExecutionException();
			long due = millis <= 0 ? 0 : Now + millis;
			waiting.Enqueue(new Work(body, due), (due, count++));
			if (free < waiting.Count && threads.Count < limit) StartThread();
			Monitor.PulseAll(gate);
		}
	}
	private void Loop() {
		Thread me = Thread.CurrentThread();
		while (true) {
			Runnable body;
			lock (gate) {
				free++;
				try {
					while (true) {
						if (waiting.TryPeek(out Work next, out _)) {
							long wait = next.Due - Now;
							if (next.Due == 0 || wait <= 0) {
								waiting.Dequeue();
								body = next.Body;
								break;
							}
							if (ending && dropLater) waiting.Clear();
							else {
								Monitor.Wait(gate, (int)System.Math.Min(wait, int.MaxValue));
								continue;
							}
						}
						bool more = !ending && (threads.Count <= core ? Monitor.Wait(gate) : Monitor.Wait(gate, idle));
						if (more || waiting.Count > 0) continue;
						threads.Remove(me);
						Monitor.PulseAll(gate);
						return;
					}
				} catch (ThreadInterruptedException) {
					continue;
				} finally {
					free--;
				}
			}
			try {
				body.Run();
			} catch (System.Exception e) {
				System.Console.Error.WriteLine("Exception in thread \"" + me.GetName() + "\" " + e);
			}
			Thread.Interrupted();
		}
	}
	public virtual void Execute(Runnable r) => Add(r, 0);
	public virtual Future<T> Submit<T>(Callable<T> body) {
		FutureTask<T> task = new(body);
		Add(task, 0);
		return task;
	}
	public virtual Future<object> Submit(Runnable body) => Submit(new CallableLambda<object>(() => { body.Run(); return null; }));
	public virtual void Shutdown() {
		lock (gate) {
			ending = true;
			Monitor.PulseAll(gate);
		}
	}
	public virtual List<Runnable> ShutdownNow() {
		lock (gate) {
			ArrayList<Runnable> left = new();
			while (waiting.TryDequeue(out Work w, out _)) left.Add(w.Body);
			ending = true;
			foreach (Thread t in threads) t.Interrupt();
			Monitor.PulseAll(gate);
			return left;
		}
	}
	public virtual bool IsShutdown() { lock (gate) return ending; }
	public virtual bool IsTerminated() { lock (gate) return ending && threads.Count == 0; }
	public virtual bool AwaitTermination(long time, TimeUnit unit) {
		long end = Now + unit.Wait(time);
		lock (gate) {
			while (!ending || threads.Count > 0) {
				long left = end - Now;
				if (left <= 0) return false;
				Monitor.Wait(gate, (int)System.Math.Min(left, int.MaxValue));
			}
			return true;
		}
	}
}
public class ScheduledThreadPoolExecutor(int core, ThreadFactory factory) : ThreadPoolExecutor(core, core, 0, TimeUnit.SECONDS, new LinkedBlockingQueue<Runnable>(), factory), ScheduledExecutorService {
	public virtual ScheduledFuture<object> Schedule(Runnable body, long delay, TimeUnit unit) {
		FutureTask<object> task = new(new CallableLambda<object>(() => { body.Run(); return null; }));
		Add(task, unit.ToMillis(delay));
		return task;
	}
	public virtual ScheduledFuture<object> ScheduleWithFixedDelay(Runnable body, long first, long delay, TimeUnit unit) {
		FutureTask<object> all = new(new CallableLambda<object>(() => null));
		void Once() {
			if (all.Cancelled) return;
			body.Run();
			if (!IsShutdown()) Add(new RunnableLambda(Once), System.Math.Max(1, unit.ToMillis(delay)));
		}
		Add(new RunnableLambda(Once), unit.ToMillis(first));
		return all;
	}
	public virtual void SetContinueExistingPeriodicTasksAfterShutdownPolicy(bool on) => dropLater = !on;
	public virtual void SetExecuteExistingDelayedTasksAfterShutdownPolicy(bool on) => dropLater = !on;
	public virtual void SetRemoveOnCancelPolicy(bool on) { }
}
public static class Executors {
	private static int number;
	public static ThreadFactory DefaultThreadFactory() => new ThreadFactoryLambda(r => new Thread(r, "pool-thread-" + Interlocked.Increment(ref number)));
	private static ThreadFactory Background() => new ThreadFactoryLambda(r => {
		Thread t = DefaultThreadFactory().NewThread(r);
		t.SetDaemon(true);
		return t;
	});
	public static ExecutorService NewFixedThreadPool(int n) => new ThreadPoolExecutor(n, n, 0, TimeUnit.SECONDS, new LinkedBlockingQueue<Runnable>(), DefaultThreadFactory());
	public static ExecutorService NewFixedThreadPool(int n, ThreadFactory f) => new ThreadPoolExecutor(n, n, 0, TimeUnit.SECONDS, new LinkedBlockingQueue<Runnable>(), f);
	public static ExecutorService NewCachedThreadPool(ThreadFactory f) => new ThreadPoolExecutor(0, int.MaxValue, 60, TimeUnit.SECONDS, null, f);
	public static ExecutorService NewWorkStealingPool() => new ThreadPoolExecutor(0, System.Environment.ProcessorCount, 10, TimeUnit.SECONDS, null, Background());
}

public class Runtime {
	private static readonly Runtime runtime = new();
	public static Runtime GetRuntime() => runtime;
	public virtual void AddShutdownHook(Thread t) => System.AppDomain.CurrentDomain.ProcessExit += (_, _) => t.Run();
	public virtual int AvailableProcessors() => System.Environment.ProcessorCount;
	public virtual long MaxMemory() => System.GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
	public virtual Process Exec(string[] command, string[] environment, File directory) {
		ProcessBuilder b = new(command);
		b.Directory(directory);
		if (environment != null) {
			b.Environment().Clear();
			foreach (string e in environment) b.Environment().Put(e[..e.IndexOf('=', 1)], e[(e.IndexOf('=', 1) + 1)..]);
		}
		return b.Start();
	}
}
public sealed class ProcessHandle {
	public static ProcessHandle Current() => new();
	public long Pid() => System.Environment.ProcessId;
}
public class Process(System.Diagnostics.Process process) {
	public virtual void Destroy() {
		try {
			process.Kill();
		} catch (System.InvalidOperationException) { }
	}
	public virtual int ExitValue() => process.HasExited ? process.ExitCode : throw new IllegalThreadStateException();
	public virtual InputStream GetInputStream() => new NetInputStream(process.StandardOutput.BaseStream);
	public virtual InputStream GetErrorStream() => new NetInputStream(process.StandardError.BaseStream);
	public virtual OutputStream GetOutputStream() => new BufferedOutputStream(new NetOutputStream(process.StandardInput.BaseStream));
	public virtual int WaitFor() {
		process.WaitForExit();
		return process.ExitCode;
	}
	public virtual bool WaitFor(long time, TimeUnit unit) => process.WaitForExit(unit.Wait(time));
}
public class ProcessBuilder(params string[] command) {
	private sealed class Variables : HashMap<string, string> { }
	private readonly Map<string, string> environment = Read();
	private string[] command = command;
	private File directory;
	private static Map<string, string> Read() {
		Variables all = new();
		foreach (System.Collections.DictionaryEntry e in System.Environment.GetEnvironmentVariables()) all.Put((string)e.Key, (string)e.Value);
		return all;
	}
	public virtual ProcessBuilder Command(List<string> c) { command = c.ToArray(System.Array.Empty<string>()); return this; }
	public virtual ProcessBuilder Directory(File d) { directory = d; return this; }
	public virtual Map<string, string> Environment() => environment;
	public virtual Process Start() {
		System.Diagnostics.ProcessStartInfo info = new(command[0]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = directory?.GetPath() ?? "" };
		for (int i = 1; i < command.Length; i++) info.ArgumentList.Add(command[i]);
		info.Environment.Clear();
		foreach (Map.Entry<string, string> e in environment.EntrySet()) info.Environment[e.GetKey()] = e.GetValue();
		try {
			return new Process(System.Diagnostics.Process.Start(info));
		} catch (System.Exception e) when (e is System.ComponentModel.Win32Exception or System.PlatformNotSupportedException) {
			throw new System.IO.IOException("Cannot run program \"" + command[0] + "\": " + e.Message, e);
		}
	}
}
