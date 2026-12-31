using System.Linq;
using Net = System.Collections.Generic;

namespace Sharpen;

public interface Iterator<out E> {
	bool HasNext();
	E Next();
	void Remove() => throw new System.NotSupportedException("remove");
}

public static class IteratorExtensions {
	public static void ForEachRemaining<E>(this Iterator<E> i, Consumer<E> action) {
		while (i.HasNext()) action.Accept(i.Next());
	}
}

public interface ListIterator<E> : Iterator<E> {
	bool HasPrevious();
	E Previous();
	int NextIndex();
	int PreviousIndex();
	void Set(E e);
	void Add(E e);
}

public interface Iterable<out E> : Net.IEnumerable<E> {
	Iterator<E> Iterator();
	Spliterator<E> Spliterator() => new Spliterator_<E>(this);
	Net.IEnumerator<E> Net.IEnumerable<E>.GetEnumerator() => new IteratorEnumerator<E>(Iterator());
	System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => new IteratorEnumerator<E>(Iterator());
}

public interface Spliterator<out E> { Net.IEnumerable<E> All { get; } }
internal sealed class Spliterator_<E>(Net.IEnumerable<E> all) : Spliterator<E> { public Net.IEnumerable<E> All => all; }

public static class IterableExtensions {
	public static void ForEach<E>(this Iterable<E> all, Consumer<E> action) {
		for (Iterator<E> i = all.Iterator(); i.HasNext(); ) action.Accept(i.Next());
	}
	public static void ForEach<K, V>(this Map<K, V> all, BiConsumer<K, V> action) {
		for (Iterator<Map.Entry<K, V>> i = all.EntrySet().Iterator(); i.HasNext(); ) {
			Map.Entry<K, V> one = i.Next();
			action.Accept(one.GetKey(), one.GetValue());
		}
	}
}

internal sealed class IteratorEnumerator<E>(Iterator<E> iterator) : Net.IEnumerator<E> {
	public E Current { get; private set; }
	object System.Collections.IEnumerator.Current => Current;
	public bool MoveNext() {
		if (!iterator.HasNext()) return false;
		Current = iterator.Next();
		return true;
	}
	public void Reset() => throw new System.NotSupportedException();
	public void Dispose() { }
}

/// <summary>An iterator over what .NET enumerates.</summary>
internal sealed class EnumeratorIterator<E>(Net.IEnumerable<E> all) : Iterator<E> {
	private readonly Net.IEnumerator<E> at = all.GetEnumerator();
	private bool known, more;
	public bool HasNext() {
		if (!known) (known, more) = (true, at.MoveNext());
		return more;
	}
	public E Next() {
		if (!HasNext()) throw new NoSuchElementException();
		known = false;
		return at.Current;
	}
}

public interface Enumeration<E> { bool HasMoreElements(); E NextElement(); }

/// <summary>A collection of Java, which .NET takes as one of its own.</summary>
public interface Collection<E> : Iterable<E>, Net.ICollection<E>, Net.IReadOnlyCollection<E> {
	// Without a member of its own, .Count would be the one of either interface and so neither.
	new int Count => Size();
	int Net.ICollection<E>.Count => Size();
	int Net.IReadOnlyCollection<E>.Count => Size();
	bool Net.ICollection<E>.IsReadOnly => false;
	void Net.ICollection<E>.Add(E item) => Add(item);
	bool Net.ICollection<E>.Contains(E item) => Contains((object)item);
	bool Net.ICollection<E>.Remove(E item) => Remove((object)item);
	void Net.ICollection<E>.Clear() => Clear();
	void Net.ICollection<E>.CopyTo(E[] array, int index) {
		System.ArgumentNullException.ThrowIfNull(array);
		System.ArgumentOutOfRangeException.ThrowIfNegative(index);
		if (array.Length - index < Size()) throw new System.ArgumentException("The array is too small.");
		foreach (E item in this) {
			if (index >= array.Length) break; // It has grown meanwhile.
			array[index++] = item;
		}
	}

	int Size();
	bool IsEmpty();
	bool Contains(object o);
	bool ContainsAll<T>(Collection<T> c);
	bool Add(E e);
	bool AddAll<T>(Collection<T> c) where T : E;
	bool Remove(object o);
	bool RemoveAll<T>(Collection<T> c);
	bool RetainAll<T>(Collection<T> c);
	bool RemoveIf(Predicate<E> filter);
	void Clear();
	T[] ToArray<T>(T[] a);
	object[] ToArray();
	T[] ToArray<T>(IntFunction<T[]> generator);
	Stream<E> Stream();
	Stream<E> ParallelStream();
}

public abstract class AbstractCollection<E> : Collection<E> {
	public abstract Iterator<E> Iterator();
	public abstract int Size();
	public int Count => Size();
	public virtual bool IsEmpty() => Size() == 0;

	public virtual bool Contains(object o) {
		for (Iterator<E> i = Iterator(); i.HasNext(); ) if (object.Equals(o, i.Next())) return true;
		return false;
	}

	public virtual bool ContainsAll<T>(Collection<T> c) {
		foreach (T t in c) if (!Contains(t)) return false;
		return true;
	}

	public virtual bool Add(E e) => throw new System.NotSupportedException();

	public virtual bool AddAll<T>(Collection<T> c) where T : E {
		bool changed = false;
		foreach (T t in c.ToArray(System.Array.Empty<T>())) changed |= Add(t);
		return changed;
	}

	public virtual bool Remove(object o) {
		for (Iterator<E> i = Iterator(); i.HasNext(); )
			if (object.Equals(o, i.Next())) {
				i.Remove();
				return true;
			}
		return false;
	}

	public virtual bool RemoveAll<T>(Collection<T> c) => RemoveWhere(e => c.Contains(e));
	public virtual bool RetainAll<T>(Collection<T> c) => RemoveWhere(e => !c.Contains(e));
	public virtual bool RemoveIf(Predicate<E> filter) => RemoveWhere(filter.Test);

	protected virtual bool RemoveWhere(System.Func<E, bool> filter) {
		bool changed = false;
		for (Iterator<E> i = Iterator(); i.HasNext(); )
			if (filter(i.Next())) {
				i.Remove();
				changed = true;
			}
		return changed;
	}

	public virtual void Clear() {
		for (Iterator<E> i = Iterator(); i.HasNext(); ) {
			i.Next();
			i.Remove();
		}
	}

	public virtual T[] ToArray<T>(T[] a) {
		int size = Size(), n = 0;
		if (a.Length < size) a = (T[])System.Array.CreateInstance(a.GetType().GetElementType(), size);
		foreach (E e in this) {
			if (n == a.Length) System.Array.Resize(ref a, n * 2 + 1);
			a[n++] = (T)(object)e;
		}
		if (n < a.Length) a[n] = default;
		return a;
	}

	public virtual object[] ToArray() => ToArray(new object[Size()]);
	public virtual T[] ToArray<T>(IntFunction<T[]> generator) => ToArray(generator.Apply(0));
	public virtual Stream<E> Stream() => new Stream<E>(this);
	public virtual Stream<E> ParallelStream() => new Stream<E>(this);
	public override string ToString() => "[" + string.Join(", ", this.Select(e => ReferenceEquals(e, this) ? "(this Collection)" : Strings.Of(e))) + "]";
}

public interface List<E> : Collection<E>, Net.IList<E>, Net.IReadOnlyList<E> {
	new E this[int index] {
		get => Get(index);
		set => Set(index, value);
	}
	E Net.IReadOnlyList<E>.this[int index] => Get(index);
	E Net.IList<E>.this[int index] {
		get => Get(index);
		set => Set(index, value);
	}
	int Net.IList<E>.IndexOf(E item) => IndexOf((object)item);
	void Net.IList<E>.Insert(int index, E item) => Add(index, item);
	void Net.IList<E>.RemoveAt(int index) => Remove(index);

	E Get(int index);
	E Set(int index, E e);
	void Add(int index, E e);
	bool AddAll<T>(int index, Collection<T> c) where T : E;
	E Remove(int index);
	int IndexOf(object o);
	int LastIndexOf(object o);
	ListIterator<E> ListIterator();
	ListIterator<E> ListIterator(int index);
	List<E> SubList(int from, int to);
	void Sort(Comparator<E> c);
}

public static class List {
	public static List<E> CopyOf<E>(Collection<E> c) => Of(c.ToArray(System.Array.Empty<E>()));
	public static List<E> Of<E>(params E[] all) => Collections.UnmodifiableList<E, E>(new ArrayList<E>((E[])all.Clone()));
}

public abstract class AbstractList<E> : AbstractCollection<E>, List<E> {
	protected internal int modCount;

	public E this[int index] {
		get => Get(index);
		set => Set(index, value);
	}
	public abstract E Get(int index);
	public virtual E Set(int index, E e) => throw new System.NotSupportedException();
	public virtual void Add(int index, E e) => throw new System.NotSupportedException();
	public virtual E Remove(int index) => throw new System.NotSupportedException();
	public override bool Add(E e) {
		Add(Size(), e);
		return true;
	}

	public virtual bool AddAll<T>(int index, Collection<T> c) where T : E {
		foreach (T t in c.ToArray(System.Array.Empty<T>())) Add(index++, t);
		return c.Size() > 0;
	}

	public virtual int IndexOf(object o) {
		for (int i = 0, n = Size(); i < n; i++) if (object.Equals(o, Get(i))) return i;
		return -1;
	}

	public virtual int LastIndexOf(object o) {
		for (int i = Size() - 1; i >= 0; i--) if (object.Equals(o, Get(i))) return i;
		return -1;
	}

	public override bool Contains(object o) => IndexOf(o) >= 0;

	public override bool Remove(object o) {
		int i = IndexOf(o);
		if (i < 0) return false;
		Remove(i);
		return true;
	}

	public override void Clear() {
		for (int i = Size() - 1; i >= 0; i--) Remove(i);
	}

	public override Iterator<E> Iterator() => new Iterator_(this, 0);
	public virtual ListIterator<E> ListIterator() => new Iterator_(this, 0);
	public virtual ListIterator<E> ListIterator(int index) => index < 0 || index > Size() ? throw new System.IndexOutOfRangeException("Index: " + index) : new Iterator_(this, index);
	public virtual List<E> SubList(int from, int to) {
		if (from < 0 || to > Size()) throw new System.IndexOutOfRangeException(from + ".." + to + " of " + Size());
		if (from > to) throw new System.ArgumentException(from + " > " + to);
		return new Part(this, from, to - from);
	}

	public virtual void Sort(Comparator<E> c) {
		int i = 0;
		foreach (E e in this.OrderBy(e => e, Comparator.ToNet(c)).ToArray()) Set(i++, e);
	}

	public override bool Equals(object o) {
		if (ReferenceEquals(o, this)) return true;
		if (o is not System.Collections.IEnumerable other || !o.GetType().GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(List<>))) return false;
		System.Collections.IEnumerator b = other.GetEnumerator();
		foreach (E e in this) if (!b.MoveNext() || !object.Equals(e, b.Current)) return false;
		return !b.MoveNext();
	}

	public override int GetHashCode() {
		int hash = 1;
		foreach (E e in this) hash = 31 * hash + (e?.GetHashCode() ?? 0);
		return hash;
	}

	private sealed class Iterator_(AbstractList<E> list, int at) : ListIterator<E> {
		private int last = -1, expected = list.modCount;
		private void Check() {
			if (list.modCount != expected) throw new ConcurrentModificationException();
		}
		public bool HasNext() => at < list.Size();
		public E Next() {
			Check();
			if (at >= list.Size()) throw new NoSuchElementException();
			return list.Get(last = at++);
		}
		public bool HasPrevious() => at > 0;
		public E Previous() {
			Check();
			if (at <= 0) throw new NoSuchElementException();
			return list.Get(last = --at);
		}
		public int NextIndex() => at;
		public int PreviousIndex() => at - 1;
		public void Remove() {
			if (last < 0) throw new System.InvalidOperationException();
			Check();
			list.Remove(last);
			if (last < at) at--;
			last = -1;
			expected = list.modCount;
		}
		public void Set(E e) => list.Set(last, e);
		public void Add(E e) {
			Check();
			list.Add(at++, e);
			last = -1;
			expected = list.modCount;
		}
	}

	private sealed class Part(AbstractList<E> list, int from, int count) : AbstractList<E> {
		private int Check(int index, int limit) => index < 0 || index >= limit ? throw new System.IndexOutOfRangeException("Index: " + index + ", Size: " + count) : from + index;
		public override int Size() => count;
		public override E Get(int index) => list.Get(Check(index, count));
		public override E Set(int index, E e) => list.Set(Check(index, count), e);
		public override void Add(int index, E e) {
			list.Add(Check(index, count + 1), e);
			count++;
			modCount++;
		}
		public override E Remove(int index) {
			E e = list.Remove(Check(index, count));
			count--;
			modCount++;
			return e;
		}
	}
}

/// <summary>The list of .NET with the methods of Java.</summary>
public class ArrayList<E> : AbstractList<E> {
	private readonly Net.List<E> all;

	public ArrayList() => all = new();
	public ArrayList(int capacity) => all = new(capacity);
	public ArrayList(Net.IEnumerable<E> c) => all = new(c);

	private int Check(int index) => (uint)index >= (uint)all.Count ? throw new System.IndexOutOfRangeException("Index " + index + " out of bounds for length " + all.Count) : index;
	public virtual void EnsureCapacity(int capacity) => all.EnsureCapacity(capacity);
	public override int Size() => all.Count;
	public override E Get(int index) => all[Check(index)];
	public override E Set(int index, E e) {
		E old = all[Check(index)];
		all[index] = e;
		return old;
	}
	public override bool Add(E e) {
		modCount++;
		all.Add(e);
		return true;
	}
	public override void Add(int index, E e) {
		if (index != all.Count) Check(index);
		modCount++;
		all.Insert(index, e);
	}
	public override E Remove(int index) {
		E old = all[Check(index)];
		modCount++;
		all.RemoveAt(index);
		return old;
	}
	public override void Clear() {
		modCount++;
		all.Clear();
	}
	protected override bool RemoveWhere(System.Func<E, bool> filter) {
		if (all.RemoveAll(e => filter(e)) == 0) return false;
		modCount++;
		return true;
	}
	public override void Sort(Comparator<E> c) {
		E[] sorted = all.OrderBy(e => e, Comparator.ToNet(c)).ToArray();
		all.Clear();
		all.AddRange(sorted);
		modCount++;
	}
	public virtual object Clone() => new ArrayList<E>(all);
}

/// <summary>What a program in C# expects of collections.</summary>
public static class CollectionExtensions {
	extension<E>(Collection<E> c) { public int Count => c.Size(); }
	extension<K, V>(Map<K, V> m) { public int Count => m.Size(); }
}

public class CopyOnWriteArraySet<E> : AbstractSet<E> {
	private readonly CopyOnWriteArrayList<E> all = new();
	public CopyOnWriteArraySet() { }
	public CopyOnWriteArraySet(Iterable<E> c) { foreach (E e in c) Add(e); }
	public override int Size() => all.Size();
	public override bool Contains(object o) => all.Contains(o);
	public override bool Add(E e) { lock (this) return !all.Contains(e) && all.Add(e); }
	public override bool Remove(object o) => all.Remove(o);
	public override void Clear() => all.Clear();
	public override Iterator<E> Iterator() => all.Iterator();
}
/// <summary>Both a list and a queue; null is allowed.</summary>
public class LinkedList<E> : ArrayList<E>, Deque<E> {
	public LinkedList() { }
	public LinkedList(Iterable<E> c) { foreach (E e in c) Add(e); }
	private E Need() => IsEmpty() ? throw new NoSuchElementException() : default;
	public virtual bool Offer(E e) => Add(e);
	public virtual void AddFirst(E e) => Add(0, e);
	public virtual void AddLast(E e) => Add(e);
	public virtual E PeekFirst() => IsEmpty() ? default : Get(0);
	public virtual E PeekLast() => IsEmpty() ? default : Get(Size() - 1);
	public virtual E PollFirst() => IsEmpty() ? default : Remove(0);
	public virtual E PollLast() => IsEmpty() ? default : Remove(Size() - 1);
	public virtual E GetFirst() { Need(); return Get(0); }
	public virtual E GetLast() { Need(); return Get(Size() - 1); }
	public virtual E RemoveFirst() { Need(); return Remove(0); }
	public virtual E RemoveLast() { Need(); return Remove(Size() - 1); }
	public virtual E Remove() => RemoveFirst();
	public virtual E Poll() => PollFirst();
	public virtual E Element() => GetFirst();
	public virtual E Peek() => PeekFirst();
	public virtual void Push(E e) => AddFirst(e);
	public virtual E Pop() => RemoveFirst();
	public virtual Iterator<E> DescendingIterator() {
		ArrayList<E> all = new(this);
		Collections.Reverse(all);
		return all.Iterator();
	}
}
/// <summary>Iterates over a copy, so that others may change the queue meanwhile.</summary>
public class ConcurrentLinkedDeque<E> : AbstractQueue<E>, Deque<E> {
	private readonly LinkedList<E> all = new();
	public override int Size() { lock (all) return all.Size(); }
	public override bool Contains(object o) { lock (all) return all.Contains(o); }
	public override bool Remove(object o) { lock (all) return all.Remove(o); }
	public override void Clear() { lock (all) all.Clear(); }
	public override bool Offer(E e) { lock (all) return all.Add(e); }
	public override E Poll() => PollFirst();
	public override E Peek() => PeekFirst();
	public virtual void AddFirst(E e) { lock (all) all.AddFirst(e); }
	public virtual void AddLast(E e) { lock (all) all.AddLast(e); }
	public virtual E PeekFirst() { lock (all) return all.PeekFirst(); }
	public virtual E PeekLast() { lock (all) return all.PeekLast(); }
	public virtual E PollFirst() { lock (all) return all.PollFirst(); }
	public virtual E PollLast() { lock (all) return all.PollLast(); }
	public virtual E GetFirst() { lock (all) return all.GetFirst(); }
	public virtual E GetLast() { lock (all) return all.GetLast(); }
	public virtual E RemoveFirst() { lock (all) return all.RemoveFirst(); }
	public virtual E RemoveLast() { lock (all) return all.RemoveLast(); }
	public virtual void Push(E e) => AddFirst(e);
	public virtual E Pop() => RemoveFirst();
	public override Iterator<E> Iterator() { lock (all) return new ArrayList<E>(all).Iterator(); }
	public virtual Iterator<E> DescendingIterator() { lock (all) return all.DescendingIterator(); }
}

public class CopyOnWriteArrayList<E> : AbstractList<E> {
	private volatile E[] all = System.Array.Empty<E>();
	private T Change<T>(System.Func<Net.List<E>, T> change) {
		lock (this) {
			Net.List<E> copy = new(all);
			T result = change(copy);
			all = copy.ToArray();
			return result;
		}
	}
	public override int Size() => all.Length;
	public override E Get(int index) => all[index];
	public override E Set(int index, E e) => Change(l => { E old = l[index]; l[index] = e; return old; });
	public override bool Add(E e) => Change(l => { l.Add(e); return true; });
	public virtual bool AddIfAbsent(E e) => Change(l => { bool isNew = !l.Contains(e); if (isNew) l.Add(e); return isNew; });
	public override void Add(int index, E e) => Change(l => { l.Insert(index, e); return true; });
	public override E Remove(int index) => Change(l => { E old = l[index]; l.RemoveAt(index); return old; });
	public override bool Remove(object o) => Change(l => { int i = l.FindIndex(e => object.Equals(e, o)); if (i >= 0) l.RemoveAt(i); return i >= 0; });
	public override void Clear() => all = System.Array.Empty<E>();
	public override Iterator<E> Iterator() => new EnumeratorIterator<E>(all);
}

public interface Queue<E> : Collection<E> {
	bool Offer(E e);
	E Remove();
	E Poll();
	E Element();
	E Peek();
}

public interface BlockingQueue<E> : Queue<E> { }

public interface Deque<E> : Queue<E> {
	void AddFirst(E e);
	void AddLast(E e);
	E GetFirst();
	E GetLast();
	E PeekFirst();
	E PeekLast();
	E PollFirst();
	E PollLast();
	E RemoveFirst();
	E RemoveLast();
	void Push(E e);
	E Pop();
	Iterator<E> DescendingIterator();
	bool RemoveFirstOccurrence(object o) => Remove(o);
}

public abstract class AbstractQueue<E> : AbstractCollection<E>, Queue<E> {
	public abstract bool Offer(E e);
	public abstract E Poll();
	public abstract E Peek();
	public override bool Add(E e) => Offer(e) ? true : throw new System.InvalidOperationException("Queue full");
	public virtual E Remove() => IsEmpty() ? throw new NoSuchElementException() : Poll();
	public virtual E Element() => IsEmpty() ? throw new NoSuchElementException() : Peek();
	public override void Clear() {
		while (!IsEmpty()) Poll();
	}
}

public class ArrayDeque<E> : AbstractQueue<E>, Deque<E> {
	private E[] all;
	private int head, size;

	public ArrayDeque() : this(16) { }
	public ArrayDeque(int capacity) => all = new E[System.Math.Max(1, capacity)];
	public ArrayDeque(Iterable<E> c) : this(16) {
		foreach (E e in c) AddLast(e);
	}

	private int Index(int i) => (head + i) % all.Length;
	private void Grow() {
		if (size < all.Length) return;
		E[] bigger = new E[all.Length * 2];
		for (int i = 0; i < size; i++) bigger[i] = all[Index(i)];
		(all, head) = (bigger, 0);
	}
	public override int Size() => size;
	public virtual void AddFirst(E e) {
		if (e == null) throw new System.NullReferenceException();
		Grow();
		head = (head + all.Length - 1) % all.Length;
		all[head] = e;
		size++;
	}
	public virtual void AddLast(E e) {
		if (e == null) throw new System.NullReferenceException();
		Grow();
		all[Index(size++)] = e;
	}
	public virtual E PeekFirst() => size == 0 ? default : all[head];
	public virtual E PeekLast() => size == 0 ? default : all[Index(size - 1)];
	public virtual E PollFirst() {
		if (size == 0) return default;
		E e = all[head];
		all[head] = default;
		head = (head + 1) % all.Length;
		size--;
		return e;
	}
	public virtual E PollLast() {
		if (size == 0) return default;
		int i = Index(--size);
		E e = all[i];
		all[i] = default;
		return e;
	}
	private void Need() {
		if (size == 0) throw new NoSuchElementException();
	}
	public virtual E GetFirst() { Need(); return PeekFirst(); }
	public virtual E GetLast() { Need(); return PeekLast(); }
	public virtual E RemoveFirst() { Need(); return PollFirst(); }
	public virtual E RemoveLast() { Need(); return PollLast(); }
	public virtual void Push(E e) => AddFirst(e);
	public virtual E Pop() => RemoveFirst();
	public override bool Offer(E e) { AddLast(e); return true; }
	public override E Poll() => PollFirst();
	public override E Peek() => PeekFirst();
	private void RemoveAt(int at) {
		for (int i = at; i < size - 1; i++) all[Index(i)] = all[Index(i + 1)];
		all[Index(--size)] = default;
	}
	public override Iterator<E> Iterator() => new Iterator_(this, 0, 1);
	public virtual Iterator<E> DescendingIterator() => new Iterator_(this, size - 1, -1);

	private sealed class Iterator_(ArrayDeque<E> of, int at, int step) : Iterator<E> {
		private int last = -1;
		public bool HasNext() => at >= 0 && at < of.size;
		public E Next() {
			if (!HasNext()) throw new NoSuchElementException();
			last = at;
			at += step;
			return of.all[of.Index(last)];
		}
		public void Remove() {
			of.RemoveAt(last);
			if (step > 0) at--;
		}
	}
}

public class PriorityQueue<E> : AbstractQueue<E> {
	private readonly Net.List<E> heap = new();
	private readonly Comparator<E> order;

	public PriorityQueue() { }
	public PriorityQueue(Comparator<E> order) => this.order = order;
	public PriorityQueue(int capacity, Comparator<E> order) => this.order = order;

	private int Compare(E a, E b) => order != null ? order.Compare(a, b) : Comparator.Natural(a, b);
	public override int Size() => heap.Count;
	public override void Clear() => heap.Clear();
	public override E Peek() => heap.Count == 0 ? default : heap[0];
	public override bool Offer(E e) {
		heap.Add(e);
		Up(heap.Count - 1);
		return true;
	}
	private void Up(int i) {
		E e = heap[i];
		for (int parent; i > 0 && Compare(e, heap[parent = (i - 1) >> 1]) < 0; i = parent) heap[i] = heap[parent];
		heap[i] = e;
	}
	private void Down(int i) {
		E e = heap[i];
		for (int child; (child = 2 * i + 1) < heap.Count; i = child) {
			if (child + 1 < heap.Count && Compare(heap[child + 1], heap[child]) < 0) child++;
			if (Compare(e, heap[child]) <= 0) break;
			heap[i] = heap[child];
		}
		heap[i] = e;
	}
	private void RemoveAt(int i) {
		E last = heap[^1];
		heap.RemoveAt(heap.Count - 1);
		if (i == heap.Count) return;
		heap[i] = last;
		Down(i);
		Up(i);
	}
	public override E Poll() {
		if (heap.Count == 0) return default;
		E e = heap[0];
		RemoveAt(0);
		return e;
	}
	public override bool Remove(object o) {
		int i = heap.FindIndex(e => object.Equals(e, o));
		if (i >= 0) RemoveAt(i);
		return i >= 0;
	}
	public override Iterator<E> Iterator() => new EnumeratorIterator<E>(heap.ToArray());
}

/// <summary>A queue that several threads can use, without a limit or with one.</summary>
public class LinkedBlockingQueue<E> : AbstractQueue<E>, BlockingQueue<E> {
	private readonly Net.LinkedList<E> all = new();
	private readonly int limit = int.MaxValue;
	public LinkedBlockingQueue() { }
	public LinkedBlockingQueue(int limit) => this.limit = limit;
	public override int Size() { lock (all) return all.Count; }
	public override bool Offer(E e) {
		if (e == null) throw new System.NullReferenceException();
		lock (all) {
			if (all.Count >= limit) return false;
			all.AddLast(e);
			return true;
		}
	}
	public override E Poll() {
		lock (all) {
			if (all.Count == 0) return default;
			E e = all.First.Value;
			all.RemoveFirst();
			return e;
		}
	}
	public override E Peek() { lock (all) return all.Count == 0 ? default : all.First.Value; }
	public override void Clear() { lock (all) all.Clear(); }
	private bool Drop(Net.LinkedListNode<E> node) {
		lock (all) {
			if (node?.List == null) return false;
			all.Remove(node);
			return true;
		}
	}
	public override bool Remove(object o) {
		lock (all) {
			for (var node = all.First; node != null; node = node.Next) if (object.Equals(o, node.Value)) return Drop(node);
			return false;
		}
	}
	public override Iterator<E> Iterator() {
		lock (all) {
			Net.List<Net.LinkedListNode<E>> copy = new();
			for (var node = all.First; node != null; node = node.Next) copy.Add(node);
			return new Copy(this, copy);
		}
	}
	private sealed class Copy(LinkedBlockingQueue<E> of, Net.List<Net.LinkedListNode<E>> all) : Iterator<E> {
		private int at;
		public bool HasNext() => at < all.Count;
		public E Next() => HasNext() ? all[at++].Value : throw new NoSuchElementException();
		public void Remove() => of.Drop(all[at - 1]);
	}
}
public class ArrayBlockingQueue<E>(int limit) : LinkedBlockingQueue<E>(limit) { }
public class ConcurrentLinkedQueue<E> : LinkedBlockingQueue<E> { }

public interface Set<E> : Collection<E> { }
public interface SortedSet<E> : Set<E> { E First(); E Last(); }
public interface NavigableSet<E> : SortedSet<E> { E Ceiling(E e); E Floor(E e); E Higher(E e); E Lower(E e); Iterator<E> DescendingIterator(); }

public static class Set {
	public static Set<E> Of<E>(params E[] all) {
		HashSet<E> set = new();
		foreach (E e in all) if (!set.Add(e)) throw new System.ArgumentException("duplicate element: " + e);
		return Collections.UnmodifiableSet<E, E>(set);
	}
}

public abstract class AbstractSet<E> : AbstractCollection<E>, Set<E> {
	public override bool Equals(object o) {
		if (ReferenceEquals(o, this)) return true;
		if (o is Set<E> same) return same.Size() == Size() && ContainsAll(same);
		return false;
	}
	public override int GetHashCode() {
		int hash = 0;
		foreach (E e in this) hash += e?.GetHashCode() ?? 0;
		return hash;
	}
}

/// <summary>A set made of the keys of a map.</summary>
public abstract class MapSet<E> : AbstractSet<E> {
	private protected Map<E, object> map;
	private protected MapSet(Map<E, object> map) => this.map = map;
	public override int Size() => map.Size();
	public override bool Contains(object o) => map.ContainsKey(o);
	public override bool Add(E e) => map.Put(e, this) == null;
	public override bool Remove(object o) => map.Remove(o) != null;
	public override void Clear() => map.Clear();
	public override Iterator<E> Iterator() => map.KeySet().Iterator();
}

public class HashSet<E> : MapSet<E> {
	public HashSet() : base(new HashMap<E, object>()) { }
	public HashSet(int capacity) : base(new HashMap<E, object>(capacity)) { }
	public HashSet(Iterable<E> c) : this() {
		foreach (E e in c) Add(e);
	}
	public virtual object Clone() => new HashSet<E>(this);
}

public class LinkedHashSet<E> : HashSet<E> {
	public LinkedHashSet() { }
	public LinkedHashSet(int capacity) : base(capacity) { }
	public LinkedHashSet(Iterable<E> c) : base(c) { }
}

public class TreeSet<E> : MapSet<E>, NavigableSet<E> {
	private TreeMap<E, object> Tree => (TreeMap<E, object>)map;
	public TreeSet() : base(new TreeMap<E, object>()) { }
	public TreeSet(Comparator<E> order) : base(new TreeMap<E, object>(order)) { }
	public TreeSet(Iterable<E> c) : this() {
		foreach (E e in c) Add(e);
	}
	public virtual E First() => Tree.FirstKey();
	public virtual E Last() => Tree.LastKey();
	public virtual E Ceiling(E e) => Tree.CeilingKey(e);
	public virtual E Floor(E e) => Tree.FloorKey(e);
	public virtual E Higher(E e) => Tree.HigherKey(e);
	public virtual E Lower(E e) => Tree.LowerKey(e);
	public virtual Iterator<E> DescendingIterator() => Tree.DescendingKeySet().Iterator();
}

public class EnumSet<E> : MapSet<E> {
	internal EnumSet(Iterable<E> c) : base(new TreeMap<E, object>()) {
		if (c != null) foreach (E e in c) Add(e);
	}
	public virtual EnumSet<E> Clone() => new EnumSet<E>(this);
}

public static class EnumSet {
	public static EnumSet<E> NoneOf<E>(System.Type type) => new(null);
	public static EnumSet<E> AllOf<E>(System.Type type) => Of(Enum.All(type).Cast<E>().ToArray());
	public static EnumSet<E> CopyOf<E>(Iterable<E> c) => new(c);
	public static EnumSet<E> Of<E>(E first, E[] rest) => Of(rest.Prepend(first).ToArray());
	public static EnumSet<E> Of<E>(params E[] all) => new(new ArrayList<E>(all));
}

public class BitSet(int bits = 64) {
	private ulong[] words = new ulong[(bits + 63) >> 6];
	public virtual bool Get(int i) => i >> 6 < words.Length && (words[i >> 6] >> (i & 63) & 1) != 0;
	public virtual void Set(int i) {
		if (i >> 6 >= words.Length) System.Array.Resize(ref words, System.Math.Max(words.Length * 2, (i >> 6) + 1));
		words[i >> 6] |= 1UL << (i & 63);
	}
}
public static class Collectors {
	private static Collector<T, object, R> Make<T, A, R>(System.Func<A> supply, System.Action<A, T> add, System.Func<A, R> finish) =>
		new CollectorOf<T, object, R>(() => supply(), (a, t) => add((A)a, t), a => finish((A)a));
	public static Collector<T, object, List<T>> ToList<T>() => Make<T, ArrayList<T>, List<T>>(() => new(), (a, t) => a.Add(t), a => a);
	public static Collector<T, object, Set<T>> ToSet<T>() => Make<T, HashSet<T>, Set<T>>(() => new(), (a, t) => a.Add(t), a => a);
	public static Collector<T, object, List<T>> ToUnmodifiableList<T>() => Make<T, ArrayList<T>, List<T>>(() => new(), (a, t) => a.Add(t), a => Collections.UnmodifiableList<T>(a));
	public static Collector<T, object, Set<T>> ToUnmodifiableSet<T>() => Make<T, HashSet<T>, Set<T>>(() => new(), (a, t) => a.Add(t), a => Collections.UnmodifiableSet<T>(a));
	public static Collector<T, object, C> ToCollection<T, C>(Supplier<C> supply) where C : Collection<T> => Make<T, C, C>(supply.Get, (a, t) => a.Add(t), a => a);
	public static Collector<object, object, string> Joining() => Joining(Strings.Chars(""));
	public static Collector<object, object, string> Joining(string between) => Joining(Strings.Chars(between));
	public static Collector<object, object, string> Joining(CharSequence between) => Make<object, Net.List<string>, string>(() => new(), (a, t) => a.Add(t.ToString()), a => string.Join(between.ToString(), a));
	public static Collector<object, object, string> Joining(CharSequence between, CharSequence before, CharSequence after) => Make<object, Net.List<string>, string>(() => new(), (a, t) => a.Add(t.ToString()), a => before + string.Join(between.ToString(), a) + after);
	public static Collector<T, object, Map<K, U>> ToMap<T, K, U>(Function<T, K> key, Function<T, U> value) =>
		Make<T, HashMap<K, U>, Map<K, U>>(() => new(), (a, t) => { if (a.PutIfAbsent(key.Apply(t), value.Apply(t)) != null) throw new System.InvalidOperationException("Duplicate key " + key.Apply(t)); }, a => a);
	public static Collector<T, object, M> ToMap<T, K, U, M>(Function<T, K> key, Function<T, U> value, BinaryOperator<U> merge, Supplier<M> make) where M : Map<K, U> =>
		Make<T, M, M>(make.Get, (a, t) => { K k = key.Apply(t); U old = a.Get(k), v = value.Apply(t); a.Put(k, old == null ? v : merge.Apply(old, v)); }, a => a);
	public static Collector<T, object, M> GroupingBy<T, K, D, A, M>(Function<T, K> key, Supplier<M> make, Collector<T, A, D> of) where M : Map<K, D> =>
		Make<T, HashMap<K, object>, M>(() => new(), (a, t) => { K k = key.Apply(t); if (!a.ContainsKey(k)) a.Put(k, of.Start()); of.Add((A)a.Get(k), t); }, a => {
			M made = make.Get();
			foreach (Map.Entry<K, object> e in a.EntrySet()) made.Put(e.GetKey(), of.Finish((A)e.GetValue()));
			return made;
		});
	public static Collector<T, object, Map<K, U>> ToMap<T, K, U>(Function<T, K> key, Function<T, U> value, BinaryOperator<U> merge) =>
		Make<T, HashMap<K, U>, Map<K, U>>(() => new(), (a, t) => { K k = key.Apply(t); U old = a.Get(k), v = value.Apply(t); a.Put(k, old == null ? v : merge.Apply(old, v)); }, a => a);
	public static Collector<T, object, Map<K, U>> ToUnmodifiableMap<T, K, U>(Function<T, K> key, Function<T, U> value) => CollectingAndThen(ToMap(key, value), new FunctionLambda<Map<K, U>, Map<K, U>>(Collections.UnmodifiableMap<K, U>));
	public static Collector<T, object, Map<K, List<T>>> GroupingBy<T, K>(Function<T, K> key) =>
		Make<T, HashMap<K, List<T>>, Map<K, List<T>>>(() => new(), (a, t) => a.ComputeIfAbsent(key.Apply(t), new FunctionLambda<K, List<T>>(_ => new ArrayList<T>())).Add(t), a => a);
	public static Collector<T, A, RR> CollectingAndThen<T, A, R, RR>(Collector<T, A, R> c, Function<R, RR> then) => new CollectorOf<T, A, RR>(c.Start, c.Add, a => then.Apply(c.Finish(a)));
}
