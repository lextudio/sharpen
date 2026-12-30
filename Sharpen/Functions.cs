namespace Sharpen;

// Each interface with one method has a class that calls a function: C# cannot write an interface as a lambda expression.
public interface Runnable { void Run(); }
public sealed class RunnableLambda(System.Action body) : Runnable { public void Run() => body(); }
public interface Callable<out V> { V Call(); }
public sealed class IterableLambda<E>(System.Func<Iterator<E>> body) : Iterable<E> { public Iterator<E> Iterator() => body(); }
public sealed class CallableLambda<V>(System.Func<V> body) : Callable<V> { public V Call() => body(); }
public interface Supplier<out T> { T Get(); }
public sealed class SupplierLambda<T>(System.Func<T> body) : Supplier<T> { public T Get() => body(); }
public interface Consumer<in T> { void Accept(T t); }
public sealed class ConsumerLambda<T>(System.Action<T> body) : Consumer<T> { public void Accept(T t) => body(t); }
public interface BiConsumer<in T, in U> { void Accept(T t, U u); }
public sealed class BiConsumerLambda<T, U>(System.Action<T, U> body) : BiConsumer<T, U> { public void Accept(T t, U u) => body(t, u); }
public interface Function<in T, out R> { R Apply(T t); }
public sealed class FunctionLambda<T, R>(System.Func<T, R> body) : Function<T, R> { public R Apply(T t) => body(t); }
public static class Function { public static Function<T, T> Identity<T>() => new FunctionLambda<T, T>(t => t); }
public interface BiFunction<in T, in U, out R> { R Apply(T t, U u); }
public sealed class BiFunctionLambda<T, U, R>(System.Func<T, U, R> body) : BiFunction<T, U, R> { public R Apply(T t, U u) => body(t, u); }
public interface UnaryOperator<T> : Function<T, T> { }
public sealed class UnaryOperatorLambda<T>(System.Func<T, T> body) : UnaryOperator<T> { public T Apply(T t) => body(t); }
public interface BinaryOperator<T> : BiFunction<T, T, T> { }
public sealed class BinaryOperatorLambda<T>(System.Func<T, T, T> body) : BinaryOperator<T> { public T Apply(T t, T u) => body(t, u); }
public interface Predicate<in T> { bool Test(T t); }
public static class Predicate { public static Predicate<T> Not<T>(Predicate<T> p) => new PredicateLambda<T>(t => !p.Test(t)); }
public sealed class PredicateLambda<T>(System.Func<T, bool> body) : Predicate<T> { public bool Test(T t) => body(t); }
public interface IntFunction<out R> { R Apply(int value); }
public sealed class IntFunctionLambda<R>(System.Func<int, R> body) : IntFunction<R> { public R Apply(int value) => body(value); }
public interface ToIntFunction<in T> { int ApplyAsInt(T t); }
public sealed class ToIntFunctionLambda<T>(System.Func<T, int> body) : ToIntFunction<T> { public int ApplyAsInt(T t) => body(t); }
public interface ToLongFunction<in T> { long ApplyAsLong(T t); }
public sealed class ToLongFunctionLambda<T>(System.Func<T, long> body) : ToLongFunction<T> { public long ApplyAsLong(T t) => body(t); }
public interface IntUnaryOperator { int ApplyAsInt(int value); static IntUnaryOperator Identity() => new IntUnaryOperatorLambda(i => i); }
public interface IntPredicate { bool Test(int value); }
public sealed class IntPredicateLambda(System.Func<int, bool> body) : IntPredicate { public bool Test(int value) => body(value); }
public sealed class IntUnaryOperatorLambda(System.Func<int, int> body) : IntUnaryOperator { public int ApplyAsInt(int value) => body(value); }

public static class PredicateExtensions {
	public static Predicate<T> Negate<T>(this Predicate<T> p) => new PredicateLambda<T>(t => !p.Test(t));
}

/// <summary>What can be compared without its type being known.</summary>
public interface AnyComparable { int CompareToAny(object other); }

public interface Comparable<in T> : AnyComparable {
	int CompareTo(T other);
	int AnyComparable.CompareToAny(object other) => CompareTo((T)other);
}

public interface Comparator<in T> { int Compare(T a, T b); }
public sealed class ComparatorLambda<T>(System.Func<T, T, int> body) : Comparator<T> { public int Compare(T a, T b) => body(a, b); }

public static class Comparator {
	/// <summary>The natural order: strings by their characters, as Java does.</summary>
	public static int Natural(object a, object b) => a switch {
		null => throw new System.NullReferenceException(),
		string s => string.CompareOrdinal(s, (string)b),
		AnyComparable c => c.CompareToAny(b),
		System.IComparable c => c.CompareTo(b),
		_ => throw new System.InvalidCastException(a.GetType() + " cannot be compared")
	};

	public static Comparator<T> NaturalOrder<T>() => new ComparatorLambda<T>((a, b) => Natural(a, b));
	public static Comparator<T> ReverseOrder<T>() => new ComparatorLambda<T>((a, b) => Natural(b, a));
	public static Comparator<T> Comparing<T, U>(Function<T, U> key) => new ComparatorLambda<T>((a, b) => Natural(key.Apply(a), key.Apply(b)));
	public static Comparator<T> Comparing<T, U>(Function<T, U> key, Comparator<U> order) => new ComparatorLambda<T>((a, b) => order.Compare(key.Apply(a), key.Apply(b)));
	public static Comparator<T> ComparingInt<T>(ToIntFunction<T> key) => new ComparatorLambda<T>((a, b) => key.ApplyAsInt(a).CompareTo(key.ApplyAsInt(b)));
	public static Comparator<T> ComparingLong<T>(ToLongFunction<T> key) => new ComparatorLambda<T>((a, b) => key.ApplyAsLong(a).CompareTo(key.ApplyAsLong(b)));
	public static Comparator<T> Reversed<T>(this Comparator<T> c) => new ComparatorLambda<T>((a, b) => c.Compare(b, a));
	public static Comparator<T> ThenComparingInt<T>(this Comparator<T> c, ToIntFunction<T> key) => new ComparatorLambda<T>((a, b) => c.Compare(a, b) is var r && r != 0 ? r : key.ApplyAsInt(a).CompareTo(key.ApplyAsInt(b)));
	public static Comparator<T> ThenComparing<T>(this Comparator<T> c, Comparator<T> next) => new ComparatorLambda<T>((a, b) => c.Compare(a, b) is var r && r != 0 ? r : next.Compare(a, b));
	public static Comparator<T> ThenComparingLong<T>(this Comparator<T> c, ToLongFunction<T> key) => new ComparatorLambda<T>((a, b) => c.Compare(a, b) is var r && r != 0 ? r : key.ApplyAsLong(a).CompareTo(key.ApplyAsLong(b)));
	internal static System.Collections.Generic.IComparer<T> ToNet<T>(Comparator<T> c) => System.Collections.Generic.Comparer<T>.Create((a, b) => c == null ? Natural(a, b) : c.Compare(a, b));
}
