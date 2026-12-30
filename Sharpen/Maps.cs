using System.Linq;
using Net = System.Collections.Generic;

namespace Sharpen;

public interface Map<K, V> {
	int Size();
	bool IsEmpty();
	bool ContainsKey(object key);
	bool ContainsValue(object value);
	V Get(object key);
	V GetOrDefault(object key, V other);
	V Put(K key, V value);
	V PutIfAbsent(K key, V value);
	void PutAll<K1, V1>(Map<K1, V1> m) where K1 : K where V1 : V;
	V Remove(object key);
	bool Remove(object key, object value);
	bool Replace(K key, V before, V after);
	V ComputeIfAbsent(K key, Function<K, V> make);
	V ComputeIfPresent(K key, BiFunction<K, V, V> change);
	void Clear();
	Set<K> KeySet();
	Collection<V> Values();
	Set<Map.Entry<K, V>> EntrySet();
}

public static class Map {
	public interface Entry<K, V> { K GetKey(); V GetValue(); V SetValue(V value); }
}

public interface SortedMap<K, V> : Map<K, V> { K FirstKey(); K LastKey(); }
public interface NavigableMap<K, V> : SortedMap<K, V> { NavigableSet<K> DescendingKeySet(); }
public interface ConcurrentMap<K, V> : Map<K, V> { }

public abstract class AbstractMap<K, V> : Map<K, V> {
	public abstract Set<Map.Entry<K, V>> EntrySet();
	public virtual int Size() => EntrySet().Size();
	public virtual bool IsEmpty() => Size() == 0;
	private Map.Entry<K, V> Find(object key) {
		for (Iterator<Map.Entry<K, V>> i = EntrySet().Iterator(); i.HasNext(); ) if (i.Next() is var e && object.Equals(key, e.GetKey())) return e;
		return null;
	}
	public virtual bool ContainsKey(object key) => Find(key) != null;
	public virtual bool ContainsValue(object value) {
		for (Iterator<Map.Entry<K, V>> i = EntrySet().Iterator(); i.HasNext(); ) if (object.Equals(value, i.Next().GetValue())) return true;
		return false;
	}
	public virtual V Get(object key) => Find(key) is { } e ? e.GetValue() : default;
	public virtual V GetOrDefault(object key, V other) => ContainsKey(key) ? Get(key) : other;
	public virtual V Put(K key, V value) => throw new System.NotSupportedException();
	public virtual V PutIfAbsent(K key, V value) {
		V now = Get(key);
		if (now == null) Put(key, value);
		return now;
	}
	public virtual void PutAll<K1, V1>(Map<K1, V1> m) where K1 : K where V1 : V {
		foreach (Map.Entry<K1, V1> e in m.EntrySet()) Put(e.GetKey(), e.GetValue());
	}
	public virtual V Remove(object key) {
		for (Iterator<Map.Entry<K, V>> i = EntrySet().Iterator(); i.HasNext(); ) {
			Map.Entry<K, V> e = i.Next();
			if (!object.Equals(key, e.GetKey())) continue;
			V old = e.GetValue();
			i.Remove();
			return old;
		}
		return default;
	}
	public virtual bool Remove(object key, object value) {
		if (!ContainsKey(key) || !object.Equals(Get(key), value)) return false;
		Remove(key);
		return true;
	}
	public virtual bool Replace(K key, V before, V after) {
		if (!ContainsKey(key) || !object.Equals(Get(key), before)) return false;
		Put(key, after);
		return true;
	}
	public virtual V ComputeIfAbsent(K key, Function<K, V> make) {
		V now = Get(key);
		if (now == null && (now = make.Apply(key)) != null) Put(key, now);
		return now;
	}
	public virtual V ComputeIfPresent(K key, BiFunction<K, V, V> change) {
		V now = Get(key);
		if (now == null) return default;
		V next = change.Apply(key, now);
		if (next == null) Remove(key);
		else Put(key, next);
		return next;
	}
	public virtual void Clear() => EntrySet().Clear();
	public virtual Set<K> KeySet() => new Keys(this);
	public virtual Collection<V> Values() => new Values_(this);

	public override bool Equals(object o) {
		if (ReferenceEquals(o, this)) return true;
		if (o is not Map<K, V> other || other.Size() != Size()) return false;
		foreach (Map.Entry<K, V> e in EntrySet()) if (!object.Equals(e.GetValue(), other.Get(e.GetKey())) || e.GetValue() == null && !other.ContainsKey(e.GetKey())) return false;
		return true;
	}
	public override int GetHashCode() {
		int hash = 0;
		foreach (Map.Entry<K, V> e in EntrySet()) hash += (e.GetKey()?.GetHashCode() ?? 0) ^ (e.GetValue()?.GetHashCode() ?? 0);
		return hash;
	}
	public override string ToString() => "{" + string.Join(", ", EntrySet().Select(e => Strings.Of(e.GetKey()) + "=" + Strings.Of(e.GetValue()))) + "}";

	private sealed class Each<T>(Iterator<Map.Entry<K, V>> i, System.Func<Map.Entry<K, V>, T> part) : Iterator<T> {
		public bool HasNext() => i.HasNext();
		public T Next() => part(i.Next());
		public void Remove() => i.Remove();
	}
	private sealed class Keys(AbstractMap<K, V> map) : AbstractSet<K> {
		public override int Size() => map.Size();
		public override bool Contains(object o) => map.ContainsKey(o);
		public override bool Remove(object o) {
			bool was = map.ContainsKey(o);
			map.Remove(o);
			return was;
		}
		public override void Clear() => map.Clear();
		public override Iterator<K> Iterator() => new Each<K>(map.EntrySet().Iterator(), e => e.GetKey());
	}
	private sealed class Values_(AbstractMap<K, V> map) : AbstractCollection<V> {
		public override int Size() => map.Size();
		public override void Clear() => map.Clear();
		public override Iterator<V> Iterator() => new Each<V>(map.EntrySet().Iterator(), e => e.GetValue());
	}
}

internal class MapEntry<K, V> : Map.Entry<K, V> {
	internal K key;
	internal V value;
	internal int hash;
	internal MapEntry<K, V> next, before, after;
	public K GetKey() => key;
	public V GetValue() => value;
	public V SetValue(V v) {
		V old = value;
		value = v;
		return old;
	}
	public override bool Equals(object o) => o is Map.Entry<K, V> e && object.Equals(key, e.GetKey()) && object.Equals(value, e.GetValue());
	public override int GetHashCode() => (key?.GetHashCode() ?? 0) ^ (value?.GetHashCode() ?? 0);
	public override string ToString() => Strings.Of(key) + "=" + Strings.Of(value);
}

/// <summary>Always keeps the order in which the keys came, so that a run does not depend on the hash codes.</summary>
/** The entries where the types are not known. */
public interface RawMap {
	System.Collections.Generic.IEnumerable<(object key, object value)> Raw();
	int RawSize { get; }
	bool RawContains(object key);
	object RawGet(object key);
	void RawPut(object key, object value);
	void RawRemove(object key);
	void RawClear();
}

public class HashMap<K, V> : AbstractMap<K, V>, RawMap {
	System.Collections.Generic.IEnumerable<(object key, object value)> RawMap.Raw() { for (MapEntry<K, V> e = first; e != null; e = e.after) yield return (e.key, e.value); }
	int RawMap.RawSize => Size();
	bool RawMap.RawContains(object key) => ContainsKey(key);
	object RawMap.RawGet(object key) => Get(key);
	void RawMap.RawPut(object key, object value) => Put((K)key, (V)value);
	void RawMap.RawRemove(object key) => Remove(key);
	void RawMap.RawClear() => Clear();
	private MapEntry<K, V>[] table;
	private MapEntry<K, V> first, last;
	private int size, changes;
	private readonly bool byAccess;

	public HashMap() : this(16) { }
	public HashMap(int capacity) : this(capacity, false) { }
	public HashMap(Map<K, V> m) : this(m.Size() * 2) => PutAll(m);
	private protected HashMap(int capacity, bool byAccess) {
		table = new MapEntry<K, V>[(int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)System.Math.Clamp(capacity, 4, 1 << 28))];
		this.byAccess = byAccess;
	}

	private static int Hash(object key) {
		int h = key == null ? 0 : key.GetHashCode();
		return h ^ (h >>> 16);
	}
	private MapEntry<K, V> Find(object key) {
		int hash = Hash(key);
		for (MapEntry<K, V> e = table[hash & (table.Length - 1)]; e != null; e = e.next) if (e.hash == hash && object.Equals(key, e.key)) return e;
		return null;
	}
	private void Append(MapEntry<K, V> e) {
		e.before = last;
		e.after = null;
		if (last == null) first = e;
		else last.after = e;
		last = e;
	}
	private void Unlink(MapEntry<K, V> e) {
		if (e.before == null) first = e.after;
		else e.before.after = e.after;
		if (e.after == null) last = e.before;
		else e.after.before = e.before;
	}
	private void Used(MapEntry<K, V> e) {
		if (!byAccess || e == last) return;
		Unlink(e);
		Append(e);
		changes++;
	}
	public override int Size() => size;
	public override bool ContainsKey(object key) => Find(key) != null;
	public override V Get(object key) {
		MapEntry<K, V> e = Find(key);
		if (e == null) return default;
		Used(e);
		return e.value;
	}
	public override V Put(K key, V value) {
		MapEntry<K, V> e = Find(key);
		if (e != null) {
			V old = e.value;
			e.value = value;
			Used(e);
			return old;
		}
		if (size >= table.Length * 3 / 4) {
			MapEntry<K, V>[] bigger = new MapEntry<K, V>[table.Length * 2];
			for (e = first; e != null; e = e.after) {
				int i = e.hash & (bigger.Length - 1);
				e.next = bigger[i];
				bigger[i] = e;
			}
			table = bigger;
		}
		e = new MapEntry<K, V> { key = key, value = value, hash = Hash(key) };
		int at = e.hash & (table.Length - 1);
		e.next = table[at];
		table[at] = e;
		Append(e);
		size++;
		changes++;
		if (RemoveEldestEntry(first)) Remove(first.key);
		return default;
	}
	protected internal virtual bool RemoveEldestEntry(Map.Entry<K, V> eldest) => false;
	public override V Remove(object key) {
		int hash = Hash(key), at = hash & (table.Length - 1);
		for (MapEntry<K, V> e = table[at], before = null; e != null; before = e, e = e.next) {
			if (e.hash != hash || !object.Equals(key, e.key)) continue;
			if (before == null) table[at] = e.next;
			else before.next = e.next;
			Unlink(e);
			size--;
			changes++;
			return e.value;
		}
		return default;
	}
	public override void Clear() {
		System.Array.Clear(table);
		first = last = null;
		size = 0;
		changes++;
	}
	public override Set<Map.Entry<K, V>> EntrySet() => new Entries(this);
	public virtual object Clone() => new HashMap<K, V>(this);

	private sealed class Entries(HashMap<K, V> map) : AbstractSet<Map.Entry<K, V>> {
		public override int Size() => map.size;
		public override void Clear() => map.Clear();
		public override Iterator<Map.Entry<K, V>> Iterator() => new Iterator_(map);
	}
	private sealed class Iterator_(HashMap<K, V> map) : Iterator<Map.Entry<K, V>> {
		private MapEntry<K, V> next = map.first, current;
		private int expected = map.changes;
		public bool HasNext() => next != null;
		public Map.Entry<K, V> Next() {
			if (expected != map.changes) throw new ConcurrentModificationException();
			current = next ?? throw new NoSuchElementException();
			next = current.after;
			return current;
		}
		public void Remove() {
			if (current == null) throw new System.InvalidOperationException();
			map.Remove(current.key);
			current = null;
			expected = map.changes;
		}
	}
}

public class LinkedHashMap<K, V> : HashMap<K, V> {
	public LinkedHashMap() { }
	public LinkedHashMap(int capacity) : base(capacity) { }
	public LinkedHashMap(Map<K, V> m) : base(m) { }
	public LinkedHashMap(int capacity, float load, bool byAccess) : base(capacity, byAccess) { }
}

public class Properties : HashMap<object, object> { }

public class ConcurrentHashMap<K, V> : AbstractMap<K, V>, ConcurrentMap<K, V> {
	private readonly System.Collections.Concurrent.ConcurrentDictionary<K, V> all = new();
	public ConcurrentHashMap() { }
	public ConcurrentHashMap(int capacity) { }
	public ConcurrentHashMap(int capacity, float load, int threads) { }
	public override int Size() => all.Count;
	public override bool ContainsKey(object key) => key is K k && all.ContainsKey(k);
	public override V Get(object key) => key is K k && all.TryGetValue(k, out V v) ? v : default;
	public override V Put(K key, V value) {
		if (value == null) throw new System.NullReferenceException();
		V old = default;
		all.AddOrUpdate(key, value, (_, before) => { old = before; return value; });
		return old;
	}
	public override V PutIfAbsent(K key, V value) {
		while (true) {
			if (all.TryGetValue(key, out V now)) return now;
			if (all.TryAdd(key, value)) return default;
		}
	}
	public override V Remove(object key) => key is K k && all.TryRemove(k, out V v) ? v : default;
	public override bool Remove(object key, object value) => key is K k && all.TryGetValue(k, out V now) && object.Equals(now, value) && all.TryRemove(new Net.KeyValuePair<K, V>(k, now));
	public override bool Replace(K key, V before, V after) => all.TryGetValue(key, out V now) && object.Equals(now, before) && all.TryUpdate(key, after, now);
	public override V ComputeIfAbsent(K key, Function<K, V> make) {
		if (all.TryGetValue(key, out V now)) return now;
		lock (all) {
			if (all.TryGetValue(key, out now)) return now;
			V made = make.Apply(key);
			return made == null ? default : all.GetOrAdd(key, made);
		}
	}
	public override V ComputeIfPresent(K key, BiFunction<K, V, V> change) {
		lock (all) return base.ComputeIfPresent(key, change);
	}
	public override void Clear() => all.Clear();
	public override Set<Map.Entry<K, V>> EntrySet() => new Entries(this);

	private sealed class Entries(ConcurrentHashMap<K, V> map) : AbstractSet<Map.Entry<K, V>> {
		public override int Size() => map.Size();
		public override void Clear() => map.Clear();
		public override Iterator<Map.Entry<K, V>> Iterator() => new Iterator_(map);
	}
	private sealed class Iterator_(ConcurrentHashMap<K, V> map) : Iterator<Map.Entry<K, V>> {
		private readonly Iterator<Net.KeyValuePair<K, V>> i = new EnumeratorIterator<Net.KeyValuePair<K, V>>(map.all);
		private K current;
		public bool HasNext() => i.HasNext();
		public Map.Entry<K, V> Next() {
			Net.KeyValuePair<K, V> e = i.Next();
			current = e.Key;
			return new Entry_(map) { key = e.Key, value = e.Value };
		}
		public void Remove() => map.Remove(current);
	}
	private sealed class Entry_(ConcurrentHashMap<K, V> map) : MapEntry<K, V>, Map.Entry<K, V> {
		V Map.Entry<K, V>.SetValue(V v) {
			map.Put(key, v);
			return base.SetValue(v);
		}
	}
}

public static class ConcurrentHashMap {
	public sealed class KeySetView<K, V> : MapSet<K> {
		internal KeySetView() : base(new ConcurrentHashMap<K, object>()) { }
		public override bool Add(K e) => map.PutIfAbsent(e, this) == null;
	}
	public static KeySetView<K, bool?> NewKeySet<K>() => new();
}

/// <summary>A sorted array: maps of JGit in an order are small or filled in their order.</summary>
public class TreeMap<K, V> : AbstractMap<K, V>, NavigableMap<K, V> {
	private readonly Net.List<MapEntry<K, V>> all = new();
	private readonly Comparator<K> order;
	private int changes;

	public TreeMap() { }
	public TreeMap(Comparator<K> order) => this.order = order;
	public TreeMap(Map<K, V> m) => PutAll(m);

	/// <summary>Where the key is, or the complement of where it belongs.</summary>
	private int Find(object key) {
		int low = 0, high = all.Count - 1;
		if (high >= 0 && Compare(all[high].key, key) < 0) return ~all.Count;
		while (low <= high) {
			int at = (low + high) >> 1, c = Compare(all[at].key, key);
			if (c == 0) return at;
			if (c < 0) low = at + 1;
			else high = at - 1;
		}
		return ~low;
	}
	private int Compare(K a, object b) => order != null ? order.Compare(a, (K)b) : Comparator.Natural(a, b);
	private K At(int i) => i >= 0 && i < all.Count ? all[i].key : default;
	public override int Size() => all.Count;
	public override bool ContainsKey(object key) => Find(key) >= 0;
	public override V Get(object key) => Find(key) is var i && i >= 0 ? all[i].value : default;
	public override V Put(K key, V value) {
		int i = Find(key);
		if (i >= 0) return all[i].SetValue(value);
		all.Insert(~i, new MapEntry<K, V> { key = key, value = value });
		changes++;
		return default;
	}
	public override V Remove(object key) {
		int i = Find(key);
		if (i < 0) return default;
		V old = all[i].value;
		all.RemoveAt(i);
		changes++;
		return old;
	}
	public override void Clear() {
		all.Clear();
		changes++;
	}
	public virtual K FirstKey() => all.Count == 0 ? throw new NoSuchElementException() : all[0].key;
	public virtual K LastKey() => all.Count == 0 ? throw new NoSuchElementException() : all[^1].key;
	internal K CeilingKey(K key) => Find(key) is var i && i >= 0 ? At(i) : At(~i);
	internal K FloorKey(K key) => Find(key) is var i && i >= 0 ? At(i) : At(~i - 1);
	internal K HigherKey(K key) => Find(key) is var i && i >= 0 ? At(i + 1) : At(~i);
	internal K LowerKey(K key) => Find(key) is var i && i >= 0 ? At(i - 1) : At(~i - 1);
	public virtual NavigableSet<K> DescendingKeySet() {
		TreeSet<K> set = new(new ComparatorLambda<K>((a, b) => Compare(b, a)));
		foreach (MapEntry<K, V> e in all) set.Add(e.key);
		return set;
	}
	public override Set<Map.Entry<K, V>> EntrySet() => new Entries(this);

	private sealed class Entries(TreeMap<K, V> map) : AbstractSet<Map.Entry<K, V>> {
		public override int Size() => map.Size();
		public override void Clear() => map.Clear();
		public override Iterator<Map.Entry<K, V>> Iterator() => new Iterator_(map);
	}
	private sealed class Iterator_(TreeMap<K, V> map) : Iterator<Map.Entry<K, V>> {
		private int at, expected = map.changes;
		public bool HasNext() => at < map.all.Count;
		public Map.Entry<K, V> Next() {
			if (expected != map.changes) throw new ConcurrentModificationException();
			if (!HasNext()) throw new NoSuchElementException();
			return map.all[at++];
		}
		public void Remove() {
			map.all.RemoveAt(--at);
			expected = ++map.changes;
		}
	}
}

public class EnumMap<K, V>(System.Type type) : TreeMap<K, V> { }

public static class Collections {
	public static readonly Set<object> EMPTY_SET = EmptySet<object>();
	public static readonly List<object> EMPTY_LIST = EmptyList<object>();
	public static Map<K, V> SynchronizedMap<K, V>(Map<K, V> m) => new LockedMap<K, V>(m);
	public static Set<E> SynchronizedSet<E>(Set<E> s) => s;
	/// <summary>A list of a subclass is not a list of the class in C#, so it gets a copy.</summary>
	public static List<T> ListOf<T>(Iterable<T> all) => all is null or List<T> ? (List<T>)all : new ArrayList<T>(all);
	public static Set<T> SetOf<T>(Iterable<T> all) => all is null or Set<T> ? (Set<T>)all : new HashSet<T>(all);
	private sealed class ViewIterator<T, E>(Iterator<T> i) : Iterator<E> where T : E {
		public bool HasNext() => i.HasNext();
		public E Next() => i.Next();
	}
	private class View<T, E>(Collection<T> all) : AbstractCollection<E> where T : E {
		public override int Size() => all.Size();
		public override bool Contains(object o) => all.Contains(o);
		public override Iterator<E> Iterator() => new ViewIterator<T, E>(all.Iterator());
		public override bool Remove(object o) => throw new System.NotSupportedException();
		public override void Clear() => throw new System.NotSupportedException();
	}
	private sealed class SetView<T, E>(Collection<T> all) : AbstractSet<E> where T : E {
		public override int Size() => all.Size();
		public override bool Contains(object o) => all.Contains(o);
		public override Iterator<E> Iterator() => new ViewIterator<T, E>(all.Iterator());
		public override bool Remove(object o) => throw new System.NotSupportedException();
		public override void Clear() => throw new System.NotSupportedException();
	}
	private sealed class ListView<T, E>(List<T> all) : AbstractList<E> where T : E {
		public override int Size() => all.Size();
		public override E Get(int index) => all.Get(index);
		public override Iterator<E> Iterator() => new ViewIterator<T, E>(all.Iterator());
		public override void Clear() => throw new System.NotSupportedException();
		public override void Sort(Comparator<E> c) => all.Sort((Comparator<T>)(object)c);
	}
	private sealed class MapView<K1, V1, K, V>(Map<K1, V1> map) : AbstractMap<K, V> where K1 : K where V1 : V {
		public override int Size() => map.Size();
		public override bool ContainsKey(object key) => map.ContainsKey(key);
		public override V Get(object key) => map.Get(key);
		public override V Remove(object key) => throw new System.NotSupportedException();
		public override Set<Map.Entry<K, V>> EntrySet() {
			HashSet<Map.Entry<K, V>> set = new();
			foreach (Map.Entry<K1, V1> e in map.EntrySet()) set.Add(new MapEntry<K, V> { key = e.GetKey(), value = e.GetValue() });
			return new SetView<Map.Entry<K, V>, Map.Entry<K, V>>(set);
		}
	}
	private sealed class LockedList<E>(List<E> all) : AbstractList<E> {
		public override int Size() { lock (this) return all.Size(); }
		public override E Get(int index) { lock (this) return all.Get(index); }
		public override E Set(int index, E e) { lock (this) return all.Set(index, e); }
		public override bool Add(E e) { lock (this) return all.Add(e); }
		public override void Add(int index, E e) { lock (this) all.Add(index, e); }
		public override E Remove(int index) { lock (this) return all.Remove(index); }
		public override bool Remove(object o) { lock (this) return all.Remove(o); }
		public override void Clear() { lock (this) all.Clear(); }
	}
	private sealed class None<E> : Enumeration<E> {
		public bool HasMoreElements() => false;
		public E NextElement() => throw new NoSuchElementException();
	}

	public static Collection<E> UnmodifiableCollection<T, E>(Collection<T> c) where T : E => new View<T, E>(c);
	public static List<E> UnmodifiableList<T, E>(List<T> l) where T : E => new ListView<T, E>(l);
	public static Set<E> UnmodifiableSet<T, E>(Collection<T> s) where T : E => new SetView<T, E>(s);
	public static Map<K, V> UnmodifiableMap<K1, V1, K, V>(Map<K1, V1> m) where K1 : K where V1 : V => new MapView<K1, V1, K, V>(m);
	public static Collection<E> UnmodifiableCollection<E>(Collection<E> c) => new View<E, E>(c);
	public static List<E> UnmodifiableList<E>(List<E> l) => new ListView<E, E>(l);
	public static Set<E> UnmodifiableSet<E>(Set<E> s) => new SetView<E, E>(s);
	public static Map<K, V> UnmodifiableMap<K, V>(Map<K, V> m) => new MapView<K, V, K, V>(m);
	public static List<E> SynchronizedList<E>(List<E> l) => new LockedList<E>(l);
	public static List<E> EmptyList<E>() => new ListView<E, E>(new ArrayList<E>());
	public static Set<E> EmptySet<E>() => new SetView<E, E>(new HashSet<E>());
	public static Map<K, V> EmptyMap<K, V>() => new MapView<K, V, K, V>(new HashMap<K, V>());
	public static Enumeration<E> EmptyEnumeration<E>() => new None<E>();
	public static Set<E> Singleton<E>(E e) {
		HashSet<E> set = new();
		set.Add(e);
		return new SetView<E, E>(set);
	}
	public static List<E> SingletonList<E>(E e) => new ListView<E, E>(new ArrayList<E>(new[] { e }));
	public static Map<K, V> SingletonMap<K, V>(K key, V value) {
		HashMap<K, V> map = new();
		map.Put(key, value);
		return new MapView<K, V, K, V>(map);
	}
	public static bool AddAll<E>(Collection<E> c, params E[] all) {
		bool changed = false;
		foreach (E e in all) changed |= c.Add(e);
		return changed;
	}
	public static void Reverse<E>(List<E> l) {
		for (int i = 0, j = l.Size() - 1; i < j; i++, j--) l.Set(i, l.Set(j, l.Get(i)));
	}
	public static void Sort<E>(List<E> l) => l.Sort(null);
	public static void Sort<E>(List<E> l, Comparator<E> c) => l.Sort(c);
	public static E Min<E>(Iterable<E> c, Comparator<E> order) {
		Iterator<E> i = c.Iterator();
		E best = i.Next();
		while (i.HasNext()) if (i.Next() is var e && order.Compare(e, best) < 0) best = e;
		return best;
	}
	public static int BinarySearch<E>(List<E> l, object key) {
		int low = 0, high = l.Size() - 1;
		while (low <= high) {
			int at = (low + high) >>> 1, c = Comparator.Natural(l.Get(at), key);
			if (c == 0) return at;
			if (c < 0) low = at + 1;
			else high = at - 1;
		}
		return -(low + 1);
	}
}

public static class Arrays {
	/// <summary>An array of arrays with sizes for more than one level.</summary>
	public static T[][] New<T>(int a, int b) {
		T[][] all = new T[a][];
		for (int i = 0; i < a; i++) all[i] = new T[b];
		return all;
	}
	public static T[][][][] New<T>(int a, int b, int c, int d) {
		T[][][][] all = new T[a][][][];
		for (int i = 0; i < a; i++) all[i] = New<T>(b, c, d);
		return all;
	}
	public static T[][][] New<T>(int a, int b, int c) {
		T[][][] all = new T[a][][];
		for (int i = 0; i < a; i++) all[i] = New<T>(b, c);
		return all;
	}
	public static bool DeepEquals(System.Array a, System.Array b) => System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(a, b);
	public static int DeepHashCode(System.Array a) => System.Collections.StructuralComparisons.StructuralEqualityComparer.GetHashCode(a);
	private sealed class Fixed<E>(E[] all) : AbstractList<E> {
		public override int Size() => all.Length;
		public override E Get(int index) => all[index];
		public override E Set(int index, E e) {
			E old = all[index];
			all[index] = e;
			return old;
		}
	}
	public static List<E> AsList<E>(params E[] all) => new Fixed<E>(all);
	public static Stream<E> Stream<E>(E[] all) => new Stream<E>(all);
	public static T[] CopyOf<T>(T[] a, int length) {
		T[] copy = new T[length];
		System.Array.Copy(a, copy, System.Math.Min(a.Length, length));
		return copy;
	}
	public static T[] CopyOfRange<T>(T[] a, int from, int to) {
		if (from > to) throw new System.ArgumentException(from + " > " + to);
		T[] copy = new T[to - from];
		System.Array.Copy(a, from, copy, 0, System.Math.Min(a.Length - from, to - from));
		return copy;
	}
	public static bool Equals(byte[] a, byte[] b) => a == null || b == null ? a == b : System.MemoryExtensions.SequenceEqual<byte>(a, b);
	public static bool Equals(byte[] a, int aFrom, int aTo, byte[] b, int bFrom, int bTo) => System.MemoryExtensions.SequenceEqual<byte>(new System.ReadOnlySpan<byte>(a, aFrom, aTo - aFrom), new System.ReadOnlySpan<byte>(b, bFrom, bTo - bFrom));
	public static bool Equals<T>(T[] a, T[] b) => a == null || b == null ? a == b : Enumerable.SequenceEqual(a, b);
	public static int HashCode(byte[] a) {
		if (a == null) return 0;
		int hash = 1;
		foreach (byte b in a) hash = 31 * hash + (sbyte)b;
		return hash;
	}
	public static int HashCode<T>(T[] a) {
		if (a == null) return 0;
		int hash = 1;
		foreach (T t in a) hash = 31 * hash + (t?.GetHashCode() ?? 0);
		return hash;
	}
	public static void Fill<T>(T[] a, T value) => System.Array.Fill(a, value);
	public static void Fill<T>(T[] a, int from, int to, T value) => System.Array.Fill(a, value, from, to - from);
	public static void Sort(long[] a) => System.Array.Sort(a);
	public static void Sort(int[] a) => System.Array.Sort(a);
	public static void Sort(long[] a, int from, int to) => System.Array.Sort(a, from, to - from);
	public static void Sort<T>(T[] a) => Sort(a, 0, a.Length, null);
	public static void Sort<T>(T[] a, Comparator<T> c) => Sort(a, 0, a.Length, c);
	public static void Sort<T>(T[] a, int from, int to, Comparator<T> c) => a.Skip(from).Take(to - from).OrderBy(e => e, Comparator.ToNet(c)).ToArray().CopyTo(a, from);
	public static int BinarySearch(long[] a, long key) => System.Array.BinarySearch(a, key);
	public static string ToString<T>(T[] a) => a == null ? "null" : "[" + string.Join(", ", a.Select(e => e is byte b ? ((sbyte)b).ToString() : Strings.Of(e))) + "]";
}

public static class Objects {
	public static bool Equals(object a, object b) => object.Equals(a, b);
	public static bool NonNull(object o) => o != null;
	public static bool IsNull(object o) => o == null;
	public static int Hash(params object[] all) => Arrays.HashCode(all);
	public static int HashCode(object o) => o?.GetHashCode() ?? 0;
	public static string ToString(object o) => Strings.Of(o);
	public static T RequireNonNull<T>(T o) => o == null ? throw new System.NullReferenceException() : o;
	public static T RequireNonNull<T>(T o, string message) => o == null ? throw new System.NullReferenceException(message) : o;
	public static T RequireNonNull<T>(T o, Supplier<string> message) => o == null ? throw new System.NullReferenceException(message.Get()) : o;
	public static int CheckFromIndexSize(int from, int size, int length) => (from | size | length) < 0 || size > length - from ? throw new System.IndexOutOfRangeException("Range [" + from + ", " + from + " + " + size + ") out of bounds for length " + length) : from;
}

public sealed class Optional<T> {
	internal readonly T value;
	internal Optional(T value) => this.value = value;
	public bool IsPresent() => value != null;
	public bool IsEmpty() => value == null;
	public T Get() => value == null ? throw new NoSuchElementException("No value present") : value;
	public T OrElse(T other) => value == null ? other : value;
	public T OrElseThrow() => Get();
	public override bool Equals(object o) => o is Optional<T> other && object.Equals(value, other.value);
	public override int GetHashCode() => value?.GetHashCode() ?? 0;
}
public static class Optional {
	public static Optional<T> Empty<T>() => new(default);
	public static Optional<T> Of<T>(T value) => new(Objects.RequireNonNull(value));
	public static Optional<T> OfNullable<T>(T value) => new(value);
}
public sealed class OptionalInt(int? value) {
	public int OrElse(int other) => value ?? other;
}

public class Stream<T>(Net.IEnumerable<T> all) : AutoCloseable {
	internal readonly Net.IEnumerable<T> all = all;
	private System.Action closing;
	internal Stream<T> OnClose(System.Action action) { closing = action; return this; }
	private Stream<R> Next<R>(Net.IEnumerable<R> next) => new(next) { closing = closing };
	public void Close() => closing?.Invoke();
	public Iterator<T> Iterator() => new EnumeratorIterator<T>(all);
	public bool AllMatch(Predicate<T> p) => all.All(p.Test);
	public bool AnyMatch(Predicate<T> p) => all.Any(p.Test);
	public bool NoneMatch(Predicate<T> p) => !all.Any(p.Test);
	public Stream<T> Filter(Predicate<T> p) => Next(all.Where(p.Test));
	public Stream<R> Map<R>(Function<T, R> f) => Next(all.Select(f.Apply));
	public Stream<R> FlatMap<R>(Function<T, Stream<R>> f) => Next(all.SelectMany(t => f.Apply(t).all));
	public IntStream MapToInt(ToIntFunction<T> f) => new(all.Select(f.ApplyAsInt));
	public LongStream MapToLong(ToLongFunction<T> f) => new(all.Select(f.ApplyAsLong));
	public Stream<T> Limit(long n) => Next(all.Take((int)n));
	public Stream<T> Sorted() => Sorted(null);
	public Stream<T> Sorted(Comparator<T> c) => Next<T>(all.OrderBy(e => e, Comparator.ToNet(c)));
	public Optional<T> FindFirst() => new(all.FirstOrDefault());
	public Optional<T> FindAny() => new(all.FirstOrDefault());
	public Optional<T> Min(Comparator<T> c) => new(all.OrderBy(e => e, Comparator.ToNet(c)).FirstOrDefault());
	public Optional<T> Max(Comparator<T> c) => Min(c.Reversed());
	public object[] ToArray() => all.Cast<object>().ToArray();
	public A[] ToArray<A>(IntFunction<A[]> make) => all.Cast<A>().ToArray();
	public void ForEach(Consumer<T> action) {
		foreach (T t in all) action.Accept(t);
	}
	public List<T> ToList() => List.Of(all.ToArray());
	public R Collect<R, A>(Collector<T, A, R> c) {
		A into = c.Start();
		foreach (T t in all) c.Add(into, t);
		return c.Finish(into);
	}
}
public static class Stream {
	public static Stream<T> Empty<T>() => new(System.Array.Empty<T>());
	public static Stream<T> Of<T>(params T[] all) => new(all);
	public static Stream<T> Concat<T>(Stream<T> a, Stream<T> b) => new(a.all.Concat(b.all));
}
public static class StreamSupport {
	public static Stream<T> Stream<T>(Spliterator<T> all, bool parallel) => new(all.All);
}
public sealed class IntStream(Net.IEnumerable<int> all) {
	internal readonly Net.IEnumerable<int> all = all;
	public IntStream Map(IntUnaryOperator f) => new(all.Select(f.ApplyAsInt));
	public OptionalInt Max() => new(all.Cast<int?>().Max());
	public int Sum() => all.Aggregate(0, (a, b) => a + b);
}
public sealed class LongStream(Net.IEnumerable<long> all) {
	public static LongStream Of(params long[] all) => new(all);
	public long Sum() => all.Aggregate(0L, (a, b) => a + b);
	public long[] ToArray() => all.ToArray();
}

public interface Collector<in T, A, out R> { A Start(); void Add(A into, T t); R Finish(A of); }
internal sealed class CollectorOf<T, A, R>(System.Func<A> supply, System.Action<A, T> add, System.Func<A, R> finish) : Collector<T, A, R> {
	public A Start() => supply();
	public void Add(A into, T t) => add(into, t);
	public R Finish(A of) => finish(of);
}
public static class Collector {
	public sealed class Characteristics { }
	public static Collector<T, object, R> Of<T, A, R>(Supplier<A> supply, BiConsumer<A, T> add, BinaryOperator<A> combine, Function<A, R> finish, params Characteristics[] all) => new CollectorOf<T, object, R>(() => supply.Get(), (a, t) => add.Accept((A)a, t), a => finish.Apply((A)a));
}
