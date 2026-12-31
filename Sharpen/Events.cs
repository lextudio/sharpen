using System;
using System.Runtime.CompilerServices;

namespace Sharpen;

/// <summary>What the events of a converted library stand on: a listener of Java for each handler that was added.</summary>
public static class Events {
	private static readonly ConditionalWeakTable<object, System.Collections.Generic.List<(string Event, Delegate Handler, Action Remove)>> added = new();

	/// <param name="listen">Adds a listener that calls the handler, and returns what removes it again.</param>
	public static void Add(object owner, string name, Delegate handler, Func<Action> listen) {
		if (handler == null) return;
		var all = added.GetValue(owner, _ => new());
		lock (all) all.Add((name, handler, listen()));
	}

	/// <summary>Removes the handler that was added last, as .NET does; one that was never added is no error.</summary>
	public static void Remove(object owner, string name, Delegate handler) {
		if (handler == null || !added.TryGetValue(owner, out var all)) return;
		lock (all) {
			int at = all.FindLastIndex(one => one.Event == name && one.Handler.Equals(handler));
			if (at < 0) return;
			all[at].Remove();
			all.RemoveAt(at);
		}
	}
}
