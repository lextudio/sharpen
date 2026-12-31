using System;
using System.Threading;
using System.Threading.Tasks;
using Sharpen;
using Thread = Sharpen.Thread;

namespace Sharpen.Tests;

/// <summary>Thread.interrupt of Java: it ends a wait, sleep or join, and nothing else.</summary>
public sealed class InterruptTests {
	private const int Long = 30_000;

	// Runs the body on a thread of its own and gives what it threw.
	private static (Thread Thread, Func<Exception> End) On(Action body) {
		Exception thrown = null;
		Thread thread = new(new RunnableLambda(() => {
			try {
				body();
			} catch (Exception e) {
				thrown = e;
			}
		}));
		thread.SetDaemon(true);
		thread.Start();
		return (thread, () => {
			thread.Join(Long);
			Assert.False(thread.IsAlive(), "The thread did not end.");
			return thrown;
		});
	}

	private static void Settle() => System.Threading.Thread.Sleep(50);

	[Fact]
	public void It_does_not_disturb_a_thread_that_takes_a_lock() {
		object gate = new();
		bool entered = false, interrupted = false;
		Thread thread;
		Func<Exception> end;
		lock (gate) {
			(thread, end) = On(() => {
				lock (gate) entered = true;
				interrupted = Thread.Interrupted();
			});
			Settle();
			thread.Interrupt();
			Settle();
		}
		Assert.Null(end());
		Assert.True(entered);
		Assert.True(interrupted);
	}

	[Fact]
	public void A_woken_wait_that_is_interrupted_still_holds_the_lock() {
		object gate = new();
		using ManualResetEventSlim ready = new();
		bool held = false;
		var (thread, end) = On(() => {
			lock (gate) {
				ready.Set();
				try {
					Monitors.Wait(gate);
				} catch (ThreadInterruptedException) { }
				held = Monitor.IsEntered(gate);
			}
		});
		Assert.True(ready.Wait(Long));
		lock (gate) {
			Monitors.NotifyAll(gate);
			Settle();
			thread.Interrupt();
			Settle();
		}
		Assert.Null(end());
		Assert.True(held);
	}

	[Theory]
	[InlineData("sleep")]
	[InlineData("wait")]
	[InlineData("condition")]
	[InlineData("join")]
	[InlineData("future")]
	[InlineData("semaphore")]
	public void It_ends_what_waits(string what) {
		object gate = new();
		ReentrantLock locked = new();
		var (other, _) = On(() => System.Threading.Thread.Sleep(Long));
		bool after = true;
		var (thread, end) = On(() => {
			try {
				switch (what) {
					case "sleep": Thread.Sleep(Long); break;
					case "wait": lock (gate) Monitors.Wait(gate); break;
					case "condition":
						locked.Lock();
						try {
							locked.NewCondition().Await();
						} finally {
							locked.Unlock();
						}
						break;
					case "join": other.Join(); break;
					case "future": new FutureTask<int>(new CallableLambda<int>(() => 0)).Get(); break;
					case "semaphore": new Semaphore(0).Acquire(); break;
				}
			} finally {
				after = Thread.CurrentThread().IsInterrupted();
			}
		});
		Settle();
		thread.Interrupt();
		Assert.IsType<ThreadInterruptedException>(end());
		Assert.False(after);
	}

	[Fact]
	public void A_thread_that_was_interrupted_does_not_start_to_wait() {
		var (_, end) = On(() => {
			Thread.CurrentThread().Interrupt();
			Thread.Sleep(Long);
		});
		Assert.IsType<ThreadInterruptedException>(end());
	}

	[Fact]
	public void What_is_done_is_not_waited_for() {
		var (other, otherEnd) = On(() => { });
		Assert.Null(otherEnd());
		FutureTask<int> task = new(new CallableLambda<int>(() => 7));
		task.Run();
		int got = 0;
		var (_, end) = On(() => {
			Thread.CurrentThread().Interrupt();
			other.Join();
			got = task.Get();
		});
		Assert.Null(end());
		Assert.Equal(7, got);
	}

	[Fact]
	public void The_one_who_holds_the_lock_can_interrupt_the_wait() {
		object gate = new();
		using ManualResetEventSlim ready = new();
		var (thread, end) = On(() => {
			lock (gate) {
				ready.Set();
				Monitors.Wait(gate);
			}
		});
		Assert.True(ready.Wait(Long));
		lock (gate) thread.Interrupt();
		Assert.IsType<ThreadInterruptedException>(end());
	}

	// A thread of the .NET pool that interrupted itself must not fail at whatever it blocks on next.
	[Fact]
	public async Task A_thread_of_the_pool_that_interrupted_itself_can_go_on() {
		object gate = new();
		using ManualResetEventSlim taken = new(), release = new();
		var (_, end) = On(() => {
			lock (gate) {
				taken.Set();
				release.Wait(Long);
			}
		});
		Assert.True(taken.Wait(Long));
		Task pooled = Task.Run(() => {
			Thread.CurrentThread().Interrupt();
			lock (gate) { }
			Thread.Interrupted();
		});
		Settle();
		release.Set();
		await pooled;
		Assert.Null(end());
	}

	[Fact]
	public void A_pool_that_is_shut_down_now_ends_without_errors() {
		for (int round = 0; round < 200; round++) {
			ExecutorService pool = Executors.NewFixedThreadPool(4);
			for (int i = 0; i < 16; i++) pool.Execute(new RunnableLambda(() => System.Threading.Thread.SpinWait(100)));
			pool.ShutdownNow();
			Assert.True(pool.AwaitTermination(30, TimeUnit.SECONDS));
		}
	}
}
