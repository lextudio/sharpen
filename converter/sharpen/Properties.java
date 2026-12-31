package sharpen;

import java.util.*;
import java.util.regex.Pattern;
import java.util.stream.Collectors;
import org.eclipse.jdt.core.dom.*;

/**
 * Which getters and setters of Java become properties of C#, for the packages that -Dproperties names. Only the declarations of these packages
 * count. A conversion that reads the sources of a library again, for what is built on it (-Donly), decides about the types that it does not write
 * first and without the others, as the conversion of the library did.
 *
 * A getter is getX() or a boolean isX(), with all that override it or that one class inherits beside it. It stays a method if one of these is
 * declared elsewhere, as in Java's own library, or if the name of the property is taken. Its setX becomes the other accessor if it is declared in
 * the same types, with the same modifiers and the type of the getter.
 *
 * A getter that changes something, as one that reads the next item of a buffer, stays a method: whoever reads a property expects nothing to
 * happen. That is one that counts a field up or down, or takes the next of something, itself or through another method of the object or of one
 * of its fields. Setting a field once, as to keep what was computed, does not count.
 */
final class Properties {
	record Property(String name, boolean settable) {}

	/** What a method does: whether it moves something itself, and which methods of its object or of its fields it calls. */
	record Effects(boolean moves, List<String> calls) {}

	private static final List<String> PACKAGES = Arrays.stream(System.getProperty("properties", "").split(",")).filter(p -> !p.isEmpty()).toList();
	/** A switch whose name begins with one of these needs no "Is" in C#: isAllowCreates() and setAllowCreates are AllowCreates. */
	private static final Pattern ORDER = Pattern.compile("is(Add|Advertise|Allow|Append|Apply|Auto|Build|Check|Create|Delete|Detect|Do|Echo|Encrypt|Expect|Export|Fetch|Follow|Force|Ignore|Include|Keep|Log|Prefer|Prune|Read|Record|Remove|Require|Retain|Return|Rewrite|Send|Set|Show|Skip|Sign|Sort|Store|Trust|Update|Use|Verify|Write)\\p{Lu}.*");
	private static final Set<String> OF_OBJECT = Set.of("Equals", "GetHashCode", "ToString", "MemberwiseClone", "ReferenceEquals", "Finalize");
	private static final Set<String> OF_EXCEPTION = Set.of("Message", "Data", "Source", "HelpLink", "StackTrace", "InnerException", "TargetSite", "HResult");

	private final Map<String, Property> getters = new HashMap<>(), setters = new HashMap<>();
	/** The methods that have been decided about, properties or not. */
	private final Set<String> decided = new HashSet<>();
	private Map<String, String> joined;

	/** The property that the method is, or gives a part of: also one of another package that overrides or implements one. */
	Property getter(IMethodBinding method) {
		return of(method, getters);
	}

	/** Whether the type has a property of this name, which hides a method of the same name in a base. */
	boolean has(ITypeBinding type, String name) {
		for (ITypeBinding at : closure(type))
			for (IMethodBinding method : at.getDeclaredMethods()) {
				Property property = getter(method);
				if (property != null && property.name().equals(name)) return true;
			}
		return false;
	}

	Property setter(IMethodBinding method) {
		return of(method, setters);
	}

	private static Property of(IMethodBinding method, Map<String, Property> accessors) {
		IMethodBinding declaration = method.getMethodDeclaration();
		Property property = accessors.get(declaration.getKey());
		if (property != null || accessors.isEmpty() || isAsked(declaration.getDeclaringClass()) || Modifier.isPrivate(declaration.getModifiers())) return property;
		String signature = signature(method);
		if (signature == null) return null;
		for (ITypeBinding at : closure(method.getDeclaringClass()))
			for (IMethodBinding base : at.getDeclaredMethods()) {
				if (Modifier.isPrivate(base.getModifiers()) || !signature.equals(signature(base))) continue;
				property = accessors.get(base.getMethodDeclaration().getKey());
				if (property != null) return property;
			}
		return null;
	}

	static Effects effects(MethodDeclaration node) {
		boolean[] moves = {false};
		List<String> calls = new ArrayList<>();
		node.accept(new ASTVisitor() {
			@Override
			public boolean visit(PostfixExpression n) {
				moves[0] |= isField(n.getOperand());
				return true;
			}

			@Override
			public boolean visit(PrefixExpression n) {
				if (n.getOperator() == PrefixExpression.Operator.INCREMENT || n.getOperator() == PrefixExpression.Operator.DECREMENT) moves[0] |= isField(n.getOperand());
				return true;
			}

			@Override
			public boolean visit(Assignment n) {
				if (n.getOperator() != Assignment.Operator.ASSIGN) moves[0] |= isField(n.getLeftHandSide());
				return true;
			}

			@Override
			public boolean visit(MethodInvocation n) {
				Expression on = n.getExpression();
				IMethodBinding called = n.resolveMethodBinding();
				if (on != null && !(on instanceof ThisExpression) && !isField(on)) return true;
				if (on != null && !(on instanceof ThisExpression) && n.getName().getIdentifier().matches("(next|read|poll|take|remove|pop|getAnd\\p{Lu}|increment|decrement|addAndGet).*")) moves[0] = true;
				if (called != null) calls.add(called.getMethodDeclaration().getKey());
				return true;
			}

			@Override
			public boolean visit(SuperMethodInvocation n) {
				calls.add(n.resolveMethodBinding().getMethodDeclaration().getKey());
				return true;
			}
		});
		return new Effects(moves[0], calls);
	}

	private static boolean isField(Expression node) {
		while (node instanceof ParenthesizedExpression in) node = in.getExpression();
		IBinding binding = node instanceof Name name ? name.resolveBinding() : node instanceof FieldAccess access ? access.resolveFieldBinding() : null;
		return binding instanceof IVariableBinding variable && variable.isField();
	}

	/** The methods that change something, with those that override them or are overridden by them. */
	private static Set<String> moving(List<ITypeBinding> types, Map<String, Effects> effects) {
		Map<String, String> same = new HashMap<>();
		Set<String> keys = new LinkedHashSet<>(effects.keySet());
		for (ITypeBinding type : types) {
			Map<String, String> first = new HashMap<>();
			for (ITypeBinding at : closure(type))
				for (IMethodBinding method : at.getDeclaredMethods()) {
					if (method.isConstructor() || Modifier.isStatic(method.getModifiers()) || Modifier.isPrivate(method.getModifiers())) continue;
					String key = method.getMethodDeclaration().getKey();
					keys.add(key);
					String signature = method.getName() + Arrays.stream(method.getParameterTypes()).map(p -> p.getErasure().getKey()).toList();
					String other = first.putIfAbsent(signature, key);
					if (other != null) same.put(find(same, key), find(same, other));
				}
		}
		Set<String> moving = new HashSet<>();
		for (var one : effects.entrySet()) if (one.getValue().moves()) moving.add(find(same, one.getKey()));
		for (boolean changed = true; changed; ) {
			changed = false;
			for (var one : effects.entrySet())
				if (one.getValue().calls().stream().anyMatch(c -> moving.contains(find(same, c)))) changed |= moving.add(find(same, one.getKey()));
		}
		return keys.stream().filter(k -> moving.contains(find(same, k))).collect(Collectors.toSet());
	}

	/** @param blocked setters that use something else with the name "value", which a set accessor of C# would take for its own */
	Properties(List<ITypeBinding> types, Set<String> blocked, Map<String, Effects> effects) {
		if (PACKAGES.isEmpty()) return;
		List<ITypeBinding> asked = types.stream().filter(Properties::isAsked).toList();
		List<ITypeBinding> before = asked.stream().filter(t -> !Translator.isWritten(t.getTypeDeclaration().getPackage().getName())).toList();
		if (!before.isEmpty() && before.size() < asked.size()) decide(before, blocked, effects);
		decide(asked, blocked, effects);
		System.out.println("Properties: " + getters.values().stream().distinct().count() + " names for " + getters.size() + " getters and " + setters.size() + " setters");
	}

	private void decide(List<ITypeBinding> asked, Set<String> blocked, Map<String, Effects> effects) {
		joined = new HashMap<>();
		Map<String, IMethodBinding> found = new LinkedHashMap<>();
		Set<String> moving = moving(asked, effects);
		// Methods with one signature that a type has, its own and those it inherits, are one.
		for (ITypeBinding type : asked) {
			Map<String, String> first = new HashMap<>();
			for (ITypeBinding at : closure(type))
				for (IMethodBinding method : at.getDeclaredMethods()) {
					String signature = signature(method);
					if (signature == null || Modifier.isPrivate(method.getModifiers()) && at != type) continue;
					String key = method.getMethodDeclaration().getKey();
					found.putIfAbsent(key, method.getMethodDeclaration());
					if (Modifier.isPrivate(method.getModifiers())) continue;
					String other = first.putIfAbsent(signature, key);
					if (other != null) joined.put(root(key), root(other));
				}
		}
		Map<String, List<IMethodBinding>> all = new LinkedHashMap<>();
		for (var one : found.entrySet()) all.computeIfAbsent(root(one.getKey()), _ -> new ArrayList<>()).add(one.getValue());

		Map<List<IMethodBinding>, String> wanted = new LinkedHashMap<>();
		for (List<IMethodBinding> group : all.values()) {
			// What an earlier layer decided holds for those that override it or implement it here.
			if (group.stream().anyMatch(m -> decided.contains(m.getKey()))) {
				follow(group, getters);
				follow(group, setters);
				continue;
			}
			String name = property(group.getFirst());
			if (name != null && !group.getFirst().getName().startsWith("getNext")
					&& group.stream().allMatch(m -> isAsked(m.getDeclaringClass()) && isGetter(m) && !moving.contains(m.getKey()))) {
				String getter = group.getFirst().getName();
				if (ORDER.matcher(getter).matches() && accessors(group, all.values(), blocked) != null && !isNameOfMethod(getter.substring(2), group)) name = getter.substring(2);
				wanted.put(group, name);
			}
		}
		// A name that a type with such a method has already for something else.
		Set<String> taken = new HashSet<>();
		for (ITypeBinding type : asked) {
			List<ITypeBinding> closure = closure(type);
			Map<String, List<IMethodBinding>> here = new HashMap<>();
			for (var one : wanted.entrySet()) {
				if (one.getKey().stream().noneMatch(m -> closure.stream().anyMatch(t -> t.getTypeDeclaration().getKey().equals(m.getDeclaringClass().getTypeDeclaration().getKey())))) continue;
				String name = one.getValue();
				List<IMethodBinding> before = here.putIfAbsent(name, one.getKey());
				if (before != null) {
					taken.add(id(before));
					taken.add(id(one.getKey()));
				}
				boolean clash = OF_OBJECT.contains(name) || one.getKey().stream().anyMatch(m -> m.getDeclaringClass().getTypeDeclaration().getName().replaceAll("<.*", "").equals(name)
						|| Arrays.stream(m.getDeclaringClass().getTypeDeclaration().getTypeParameters()).anyMatch(p -> p.getName().equals(name)));
				Set<String> own = one.getKey().stream().map(IMethodBinding::getKey).collect(Collectors.toSet());
				for (ITypeBinding at : closure) {
					clash |= Arrays.stream(at.getDeclaredMethods()).anyMatch(m -> !own.contains(m.getMethodDeclaration().getKey()) && getters.containsKey(m.getMethodDeclaration().getKey())
							&& getters.get(m.getMethodDeclaration().getKey()).name().equals(name));
					clash |= Arrays.stream(at.getDeclaredFields()).anyMatch(f -> f.getName().equals(name));
					clash |= Arrays.stream(at.getDeclaredTypes()).anyMatch(t -> t.getName().replaceAll("<.*", "").equals(name));
					// name() of an enum is called on the base class where a property hides it.
					if (!at.getErasure().getQualifiedName().equals("java.lang.Enum"))
						clash |= Arrays.stream(at.getDeclaredMethods()).anyMatch(m -> !m.isConstructor() && pascal(m.getName()).equals(name) && !own.contains(m.getMethodDeclaration().getKey()));
					clash |= OF_EXCEPTION.contains(name) && at.getQualifiedName().equals("java.lang.Throwable");
				}
				if (clash) taken.add(id(one.getKey()));
			}
		}
		for (var one : wanted.entrySet()) {
			if (taken.contains(id(one.getKey()))) continue;
			List<IMethodBinding> accessors = accessors(one.getKey(), all.values(), blocked);
			Property property = new Property(one.getValue(), accessors != null);
			for (IMethodBinding method : one.getKey()) getters.put(method.getKey(), property);
			if (accessors != null) for (IMethodBinding method : accessors) setters.put(method.getKey(), property);
		}
		decided.addAll(found.keySet());
	}

	private static boolean isNameOfMethod(String name, List<IMethodBinding> group) {
		return group.stream().anyMatch(one -> closure(one.getDeclaringClass()).stream().anyMatch(at -> Arrays.stream(at.getDeclaredMethods()).anyMatch(m -> !m.isConstructor() && pascal(m.getName()).equals(name))
				|| Arrays.stream(at.getDeclaredFields()).anyMatch(f -> f.getName().equals(name))));
	}

	private static void follow(List<IMethodBinding> group, Map<String, Property> accessors) {
		for (IMethodBinding method : group) {
			Property property = accessors.get(method.getKey());
			if (property == null) continue;
			for (IMethodBinding other : group) accessors.putIfAbsent(other.getKey(), property);
			return;
		}
	}

	/** The group of setters that goes with the getters, or null. */
	private static List<IMethodBinding> accessors(List<IMethodBinding> getter, Collection<List<IMethodBinding>> all, Set<String> blocked) {
		String name = "set" + getter.getFirst().getName().replaceFirst("^(get|is)", "");
		Map<String, IMethodBinding> byType = new HashMap<>();
		for (IMethodBinding method : getter) byType.put(method.getDeclaringClass().getKey(), method);
		for (List<IMethodBinding> group : all) {
			if (group.size() != getter.size() || !group.getFirst().getName().equals(name)) continue;
			boolean fits = group.stream().allMatch(set -> {
				IMethodBinding get = byType.get(set.getDeclaringClass().getKey());
				return get != null && set.getParameterTypes().length == 1 && set.getTypeParameters().length == 0 && !Modifier.isStatic(set.getModifiers())
						&& set.getReturnType().getName().equals("void") && set.getModifiers() == get.getModifiers() && !set.isVarargs() && !blocked.contains(set.getKey())
						&& set.getParameterTypes()[0].getKey().equals(get.getReturnType().getKey());
			});
			if (fits) return group;
		}
		return null;
	}

	private static String id(List<IMethodBinding> group) {
		return group.getFirst().getKey();
	}

	private static boolean isAsked(ITypeBinding type) {
		ITypeBinding declaration = type.getTypeDeclaration();
		if (!declaration.isFromSource() || declaration.getPackage() == null) return false;
		String name = declaration.getPackage().getName();
		return PACKAGES.stream().anyMatch(p -> name.equals(p) || name.startsWith(p + "."));
	}

	/** get and set methods by name, and by the type of what they take; null for others. */
	private static String signature(IMethodBinding method) {
		if (method.isConstructor() || Modifier.isStatic(method.getModifiers())) return null;
		int parameters = method.getParameterTypes().length;
		if (parameters == 0 && method.getName().matches("(get|is)\\p{Lu}.*")) return method.getName();
		if (parameters == 1 && method.getName().matches("set\\p{Lu}.*")) return method.getName() + " " + method.getParameterTypes()[0].getErasure().getKey();
		return null;
	}

	private static String property(IMethodBinding method) {
		if (method.getParameterTypes().length != 0) return null;
		return pascal(method.getName().startsWith("get") ? method.getName().substring(3) : method.getName());
	}

	private static boolean isGetter(IMethodBinding method) {
		String type = method.getReturnType().getName();
		return method.getTypeParameters().length == 0 && !type.equals("void") && (!method.getName().startsWith("is") || type.equals("boolean") || type.equals("Boolean"));
	}

	private static List<ITypeBinding> closure(ITypeBinding type) {
		List<ITypeBinding> all = new ArrayList<>(List.of(type));
		for (int i = 0; i < all.size(); i++) {
			ITypeBinding one = all.get(i);
			if (one.getSuperclass() != null && !all.contains(one.getSuperclass())) all.add(one.getSuperclass());
			for (ITypeBinding base : one.getInterfaces()) if (!all.contains(base)) all.add(base);
		}
		return all;
	}

	private static String pascal(String name) {
		return Character.toUpperCase(name.charAt(0)) + name.substring(1);
	}

	private String root(String key) {
		return find(joined, key);
	}

	private static String find(Map<String, String> joined, String key) {
		String at = key;
		while (joined.containsKey(at) && !joined.get(at).equals(at)) at = joined.get(at);
		if (!at.equals(key)) joined.put(key, at);
		return at;
	}
}
