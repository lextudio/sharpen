package sharpen;

import java.io.IOException;
import java.nio.file.*;
import java.util.*;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.function.Consumer;
import java.util.stream.*;
import org.eclipse.jdt.core.JavaCore;
import org.eclipse.jdt.core.dom.*;

/**
 * Translates Java to C# regularly: the Java library stays what it is (a support library in C# has the same types and methods, in the
 * namespace Sharpen), only what .NET itself creates, throws or prints has the .NET type. All files are read first, because names and
 * visibility are decided for a method together with everything that overrides it.
 *
 * Usage: java -Droots=(package)=(namespace),... [-Donly=(package),...] Translator (source folder) (target folder) (class path...)
 */
public final class Translator {
	private static final Map<String, String> TYPES = new HashMap<>();
	/** Static classes with the methods that the .NET type does not have. */
	private static final Map<String, String> HELPERS = new HashMap<>();
	private static final Set<String> VARIANT = Set.of("java.util.Comparator", "java.lang.Comparable", "java.lang.Iterable", "java.util.Iterator", "java.util.concurrent.Callable");
	/** Those of the support library that C# converts to the same of a base type. */
	private static final Set<String> COVARIANT = Set.of("java.lang.Iterable", "java.util.Iterator", "java.util.concurrent.Callable", "java.util.function.Supplier");
	private static final Set<String> KEYWORDS = Set.of(("abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false "
			+ "finally fixed float for foreach goto if implicit in int interface internal is lock long namespace new null object operator out override params private protected public readonly ref return sbyte sealed "
			+ "short sizeof stackalloc static string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual void volatile while").split(" "));

	static {
		String[] types = {"java.lang.Object", "object", "java.lang.Void", "object", "java.lang.String", "string", "java.lang.Class", "System.Type", "java.lang.Throwable", "System.Exception",
				"java.lang.Exception", "System.Exception", "java.lang.RuntimeException", "System.Exception", "java.lang.Error", "System.Exception", "java.lang.OutOfMemoryError", "System.OutOfMemoryException",
				"java.lang.ClassCastException", "System.InvalidCastException", "java.lang.NullPointerException", "System.NullReferenceException", "java.lang.IllegalArgumentException", "System.ArgumentException",
				"java.lang.IllegalStateException", "System.InvalidOperationException", "java.lang.IndexOutOfBoundsException", "System.IndexOutOfRangeException",
				"java.lang.ArrayIndexOutOfBoundsException", "System.IndexOutOfRangeException", "java.lang.StringIndexOutOfBoundsException", "System.IndexOutOfRangeException",
				"java.lang.UnsupportedOperationException", "System.NotSupportedException", "java.lang.ArithmeticException", "System.ArithmeticException",
				"java.lang.InterruptedException", "System.Threading.ThreadInterruptedException", "java.lang.SecurityException", "System.Security.SecurityException", "java.io.IOException", "System.IO.IOException",
				"java.io.EOFException", "System.IO.EndOfStreamException", "java.io.FileNotFoundException", "System.IO.FileNotFoundException", "java.lang.CloneNotSupportedException", "System.NotSupportedException",
				"java.lang.Integer", "int?", "java.lang.Long", "long?", "java.lang.Short", "short?", "java.lang.Byte", "byte?", "java.lang.Character", "char?", "java.lang.Boolean", "bool?", "java.lang.Float", "float?",
				"java.lang.Double", "double?", "java.lang.reflect.Constructor", "Sharpen.Constructor", "java.lang.Enum", "Sharpen.Enum", "java.net.Proxy.Type", "Sharpen.ProxyType", "java.net.Authenticator.RequestorType", "Sharpen.AuthenticatorRequestorType", "java.lang.Number", "object"};
		for (int i = 0; i < types.length; i += 2) {
			TYPES.put(types[i], types[i + 1]);
			if (types[i + 1].endsWith("Exception")) HELPERS.put(types[i], "Throwables");
		}
		HELPERS.put("java.lang.String", "Strings");
		HELPERS.put("java.lang.Class", "Classes");
		for (String boxed : new String[] {"Integer", "Long", "Short", "Byte", "Character", "Boolean", "Float", "Double"}) HELPERS.put("java.lang." + boxed, boxed);
		HELPERS.put("java.lang.Number", "Number");
		HELPERS.put("java.lang.System", "JavaSystem");
		HELPERS.put("java.lang.Math", "JavaMath");
	}

	private static final Map<String, String> RENAMED = Map.ofEntries(Map.entry("java.lang.String.startsWith", "StartsWithOrdinal"), Map.entry("java.lang.String.endsWith", "EndsWithOrdinal"),
			Map.entry("java.lang.String.indexOf", "IndexOfOrdinal"), Map.entry("java.lang.String.lastIndexOf", "LastIndexOfOrdinal"), Map.entry("java.lang.String.compareTo", "CompareToOrdinal"),
			Map.entry("java.lang.String.split", "SplitRegex"), Map.entry("java.lang.String.trim", "TrimAscii"), Map.entry("java.lang.String.substring2", "SubstringTo"));
	private static final Set<String> HIDDEN = Set.of("java.lang.Class.getMethod", "java.lang.Class.getFields", "java.lang.Class.getConstructor");

	private record Unit(Path path, String text, CompilationUnit ast) {}

	private final List<Unit> units = new ArrayList<>();
	/** Methods that override each other have one name and one visibility. */
	private final Map<String, String> groups = new HashMap<>();
	private final Map<String, Integer> visibility = new HashMap<>();
	private final Map<String, String> methodNames = new HashMap<>();
	private final Map<String, Integer> typeVisibility = new HashMap<>();
	private final Map<String, Integer> ordinals = new HashMap<>();
	private final Map<String, Set<String>> namespaces = new HashMap<>();
	/** The exceptions of Java that documentation can point at. */
	private static final Set<String> NAMED_EXCEPTIONS = Set.of("java.lang.Exception", "java.lang.RuntimeException", "java.lang.IllegalArgumentException", "java.lang.IllegalStateException",
			"java.lang.UnsupportedOperationException", "java.lang.NullPointerException", "java.lang.InterruptedException", "java.lang.SecurityException", "java.io.IOException",
			"java.io.FileNotFoundException", "java.io.EOFException");
	/** Whether Javadoc becomes documentation of C#. */
	private static final boolean XML_DOCS = on("XmlDocs");
	/** Whether constants are named as those of C# are: MaxValue rather than MAX_VALUE. */
	private static final boolean CONSTANTS = on("Constants");
	/** Whether the names of interfaces begin with I, as those of C# do. */
	private static final boolean INTERFACES = on("Interfaces");
	/** Names that .NET has for interfaces of its own, which a converted one would be mistaken for. */
	private static final Set<String> INTERFACES_OF_NET = Set.of("IAsyncDisposable", "ICloneable", "IComparable", "IDisposable", "IEnumerable", "IEnumerator", "IEquatable",
			"IFormattable", "IObservable", "IObserver", "IProgress", "IServiceProvider");
	/** The top level types of the sources with their namespaces, as Java names them. */
	private final Set<String> javaTypes = new HashSet<>();
	/** Whether the groups of constants that -Denums names get enums and overloads that take them. */
	private static final boolean ENUMS = on("Enums");
	/** A group of constants as an enum, and the parameters that take one of them. */
	private record EnumOfConstants(String name, String prefix, ITypeBinding constants, List<IVariableBinding> members, List<Use> uses) {
	}
	private record Use(IMethodBinding method, int parameter) {
	}
	private final List<EnumOfConstants> enums = new ArrayList<>();
	/** The names of the parameters of each method, by its key. */
	private final Map<String, List<String>> parameterNames = new HashMap<>();
	/** Whether listeners can be added as handlers of events. */
	private static final boolean EVENTS = on("Events");
	/** Whether "await" can wait for the futures of the library. */
	private static final boolean AWAIT = on("Await");
	private final Set<String> missing = new TreeSet<>();
	private final Set<String> takenValue = new HashSet<>();
	/** For each type that was asked about, the new names of its constants by their Java names. */
	private final Map<String, Map<String, String>> constantNames = new HashMap<>();
	private final Map<String, Properties.Effects> effects = new HashMap<>();
	private Properties properties;
	/** Inner classes that the constructor of their base calls, with what it calls of them. */
	private final Map<String, String> early = new HashMap<>();

	public static void main(String[] args) throws IOException {
		new Translator().run(Path.of(args[0]), Path.of(args[1]), Arrays.copyOfRange(args, 2, args.length));
	}

	private void run(Path source, Path target, String[] classPath) throws IOException {
		String[] names;
		try (var all = Files.walk(source)) {
			names = all.map(Path::toString).filter(f -> f.endsWith(".java")).sorted().toArray(String[]::new);
		}
		String[] encodings = new String[names.length];
		Arrays.fill(encodings, "UTF-8");
		ASTParser parser = ASTParser.newParser(AST.getJLSLatest());
		Map<String, String> options = JavaCore.getOptions();
		JavaCore.setComplianceOptions(JavaCore.VERSION_25, options);
		options.put(JavaCore.COMPILER_DOC_COMMENT_SUPPORT, JavaCore.ENABLED);
		parser.setCompilerOptions(options);
		parser.setEnvironment(classPath, new String[] {source.toString()}, new String[] {"UTF-8"}, true);
		parser.setResolveBindings(true);
		parser.createASTs(names, encodings, new String[0], new FileASTRequestor() {
			@Override
			public void acceptAST(String path, CompilationUnit unit) {
				try {
					units.add(new Unit(Path.of(path), Files.readString(Path.of(path)), unit));
				} catch (IOException e) {
					throw new java.io.UncheckedIOException(e);
				}
			}
		}, null);
		prepare();
		findEarlyCalls();
		int failed = 0;
		int read = units.size();
		units.removeIf(unit -> !isWritten(unit.ast.getPackage().getName().getFullyQualifiedName()));
		if (units.size() < read) System.out.println("Of other assemblies: " + (read - units.size()) + " files");
		for (Unit unit : units) {
			String text;
			try {
				text = new File(unit).translate();
			} catch (RuntimeException e) {
				failed++;
				System.out.println("FAILED " + source.relativize(unit.path) + ": " + e + " " + Arrays.stream(e.getStackTrace()).limit(6).toList());
				continue;
			}
			Path file = target.resolve(source.relativize(unit.path).toString().replaceAll("\\.java$", ".cs"));
			Files.createDirectories(file.getParent());
			Files.writeString(file, text);
		}
		System.out.println("Translated " + (units.size() - failed) + " of " + units.size() + " files");
		if (failed > 0) System.exit(1);
	}

	/**
	 * Java gives an inner class the instance around it and what it captured before the constructor of the base class runs; a constructor of C# does
	 * so after that. A class that the base calls while it is made, and that needs one of these then, gets a primary constructor.
	 */
	private void findEarlyCalls() {
		Map<String, List<IMethodBinding>> calls = new HashMap<>();
		Map<String, Set<IMethodBinding>> constructors = new HashMap<>();
		Map<ITypeBinding, ASTNode> inner = new LinkedHashMap<>();
		Map<String, ASTNode> needs = new HashMap<>();
		for (Unit unit : units) unit.ast.accept(new ASTVisitor() {
			private void type(ITypeBinding type, ASTNode node) {
				if (type.isNested() && !Modifier.isStatic(type.getModifiers()) && type.isClass() && type.getSuperclass() != null && type.getSuperclass().isFromSource() && !type.isRecord()) inner.put(type, node);
			}

			@Override
			public boolean visit(TypeDeclaration node) {
				if (isWritten(unit.ast.getPackage().getName().getFullyQualifiedName())) type(node.resolveBinding(), node);
				return true;
			}

			@Override
			public boolean visit(AnonymousClassDeclaration node) {
				if (isWritten(unit.ast.getPackage().getName().getFullyQualifiedName())) type(node.resolveBinding(), node);
				return true;
			}

			@Override
			public boolean visit(MethodDeclaration node) {
				IMethodBinding method = node.resolveBinding();
				List<IMethodBinding> all = new ArrayList<>();
				if (node.getBody() != null) node.getBody().accept(new ASTVisitor() {
					@Override
					public boolean visit(MethodInvocation call) {
						if (call.getExpression() == null || call.getExpression() instanceof ThisExpression) all.add(call.resolveMethodBinding().getMethodDeclaration());
						return true;
					}

					@Override
					public boolean visit(SuperMethodInvocation call) {
						all.add(call.resolveMethodBinding().getMethodDeclaration());
						return true;
					}

					@Override
					public boolean visit(LambdaExpression node) {
						return false;
					}

					@Override
					public boolean visit(AnonymousClassDeclaration node) {
						return false;
					}
				});
				calls.put(method.getKey(), all);
				needs.put(method.getKey(), node);
				if (method.isConstructor()) constructors.computeIfAbsent(method.getDeclaringClass().getErasure().getKey(), _ -> new LinkedHashSet<>()).add(method);
				return true;
			}
		});
		inner.forEach((type, _) -> {
			Deque<IMethodBinding> open = new ArrayDeque<>();
			for (ITypeBinding base = type.getSuperclass(); base != null; base = base.getSuperclass()) open.addAll(constructors.getOrDefault(base.getErasure().getKey(), Set.of()));
			Set<String> seen = new HashSet<>();
			while (!open.isEmpty()) {
				IMethodBinding method = open.pop();
				if (!method.isConstructor() && !Modifier.isStatic(method.getModifiers())) {
					for (IMethodBinding own : type.getDeclaredMethods()) if (overrides(own, method)) method = own.getMethodDeclaration();
				}
				if (!seen.add(method.getKey())) continue;
				if (method.getDeclaringClass().isEqualTo(type.getTypeDeclaration()) && needs.get(method.getKey()) instanceof ASTNode body && usesOuter(body, type))
					early.put(type.getKey(), type.getBinaryName() + "." + method.getName());
				open.addAll(calls.getOrDefault(method.getKey(), List.of()));
			}
		});
	}

	private static boolean usesOuter(ASTNode body, ITypeBinding type) {
		boolean[] found = {false};
		body.accept(new ASTVisitor() {
			@Override
			public boolean visit(SimpleName node) {
				IBinding binding = node.resolveBinding();
				ITypeBinding owner = binding instanceof IVariableBinding v && v.isField() && !Modifier.isStatic(v.getModifiers()) ? v.getDeclaringClass() : binding instanceof IMethodBinding m && !Modifier.isStatic(m.getModifiers()) ? m.getDeclaringClass() : null;
				boolean isMember = node.getParent() instanceof FieldAccess || node.getParent() instanceof QualifiedName q && q.getName() == node || node.getParent() instanceof MethodInvocation call && call.getName() == node && call.getExpression() != null;
				if (owner != null && !isMember && !type.isSubTypeCompatible(owner.getErasure()) && !type.getErasure().isSubTypeCompatible(owner.getErasure())) found[0] = true;
				if (binding instanceof IVariableBinding v && !v.isField() && v.getDeclaringMethod() != null && body instanceof MethodDeclaration own && !v.getDeclaringMethod().isEqualTo(own.resolveBinding()) && v.isEffectivelyFinal()) found[0] = true;
				return true;
			}

			@Override
			public boolean visit(ThisExpression node) {
				if (node.getQualifier() != null) found[0] = true;
				return true;
			}
		});
		return found[0];
	}

	// ---- what is decided for all files together

	private static final int PRIVATE = 0, INTERNAL = 1, PROTECTED = 2, PUBLIC = 3;
	private static final String[] VISIBILITY = {"private", "internal", "protected internal", "public"};

	private void prepare() {
		List<IMethodBinding> methods = new ArrayList<>();
		List<ITypeBinding> types = new ArrayList<>();
		for (Unit unit : units) {
			String namespace = namespace(unit.ast.getPackage().getName().getFullyQualifiedName());
			for (String part = namespace; part.contains("."); part = part.substring(0, part.lastIndexOf('.')))
				namespaces.computeIfAbsent(part.substring(0, part.lastIndexOf('.')), _ -> new HashSet<>()).add(part.substring(part.lastIndexOf('.') + 1));
			for (Object type : unit.ast.types()) {
				namespaces.computeIfAbsent(namespace, _ -> new HashSet<>()).add(((AbstractTypeDeclaration) type).getName().getIdentifier());
				javaTypes.add(namespace + "." + ((AbstractTypeDeclaration) type).getName().getIdentifier());
			}
			unit.ast.accept(new ASTVisitor() {
				@Override
				public boolean visit(TypeDeclaration node) {
					return add(node.resolveBinding());
				}

				@Override
				public boolean visit(EnumDeclaration node) {
					int i = 0;
					for (Object constant : node.enumConstants()) ordinals.put(((EnumConstantDeclaration) constant).resolveVariable().getKey(), i++);
					return add(node.resolveBinding());
				}

				@Override
				public boolean visit(AnonymousClassDeclaration node) {
					return add(node.resolveBinding());
				}

				@Override
				public boolean visit(MethodDeclaration node) {
					effects.put(node.resolveBinding().getMethodDeclaration().getKey(), Properties.effects(node));
					parameterNames.put(node.resolveBinding().getMethodDeclaration().getKey(), ((List<?>) node.parameters()).stream().map(o -> ((SingleVariableDeclaration) o).getName().getIdentifier()).toList());
					if (node.getName().getIdentifier().startsWith("set") && node.parameters().size() == 1 && takesValue(node)) takenValue.add(node.resolveBinding().getKey());
					return true;
				}

				private boolean add(ITypeBinding type) {
					types.add(type);
					Collections.addAll(methods, type.getDeclaredMethods());
					return true;
				}
			});
		}
		for (ITypeBinding type : types)
			if (type.getDeclaringClass() == null && !type.isAnonymous() && !type.isLocal()) namespaces.computeIfAbsent(namespace(type.getPackage().getName()), _ -> new HashSet<>()).add(typeName(type));
		properties = new Properties(types, takenValue, effects);
		for (ITypeBinding type : types) {
			int own = type.isAnonymous() || type.isLocal() ? INTERNAL : Math.max(INTERNAL, visibility(type.getModifiers(), isInInterface(type)));
			typeVisibility.put(type.getKey(), own == PROTECTED && type.getDeclaringClass() != null && isGeneric(type.getDeclaringClass()) ? PUBLIC : own);
		}
		for (IMethodBinding method : methods) {
			if (method.isConstructor() || Modifier.isStatic(method.getModifiers()) || Modifier.isPrivate(method.getModifiers())) continue;
			for (ITypeBinding base : allBases(method.getDeclaringClass()))
				for (IMethodBinding other : base.getDeclaredMethods())
					if (overrides(method, other)) groups.put(root(method), root(other));
			// Two bases without a relation can have the same method, which one method of the class then implements for both. That is covered by overriding both.
		}
		for (IMethodBinding method : methods) {
			int own = visibility(method.getModifiers(), method.getDeclaringClass().isInterface());
			if (own == PRIVATE && (method.getDeclaringClass().isNested() || isGeneric(method.getDeclaringClass()))) own = INTERNAL;
			visibility.merge(root(method), own, Math::max);
		}
		for (IMethodBinding method : methods) {
			if (method.isConstructor()) continue;
			ITypeBinding type = method.getDeclaringClass();
			String name = pascal(method.getName());
			Set<String> taken = new HashSet<>();
			taken.add(typeName(type));
			for (ITypeBinding nested : type.getDeclaredTypes()) taken.add(typeName(nested));
			for (IVariableBinding field : type.getDeclaredFields()) taken.add(field.getName());
			// "dispose()" of Java does not mean close, as Dispose does for "using".
			if (taken.contains(name) || name.equals("Dispose") && method.getParameterTypes().length == 0) methodNames.put(root(method), "Do" + name);
		}
		readEnums(types);
		// What is seen from outside has to consist of what is seen from outside.
		for (boolean changed = true; changed; ) {
			changed = false;
			for (ITypeBinding type : types) {
				if (type.isAnonymous() || type.isLocal()) continue;
				int own = seen(type);
				if (type.getSuperclass() != null) changed |= raise(type.getSuperclass(), own);
				if (type.isInterface()) for (ITypeBinding base : type.getInterfaces()) changed |= raise(base, own);
				for (ITypeBinding parameter : type.getTypeParameters()) for (ITypeBinding bound : parameter.getTypeBounds()) changed |= raise(bound, own);
				for (IVariableBinding field : type.getDeclaredFields()) changed |= raise(field.getType(), Math.min(own, visibility(field.getModifiers(), type.isInterface())));
				for (IMethodBinding method : type.getDeclaredMethods()) {
					int level = Math.min(own, visibility.getOrDefault(root(method), INTERNAL));
					changed |= raise(method.getReturnType(), level);
					for (ITypeBinding parameter : method.getParameterTypes()) changed |= raise(parameter, level);
					for (ITypeBinding parameter : method.getTypeParameters()) for (ITypeBinding bound : parameter.getTypeBounds()) changed |= raise(bound, level);
				}
			}
		}
	}

	/**
	 * The file that -Denums names has a line for each enum: its name, "Class.PREFIX" of the constants, and what takes them, as
	 * "Class.method:parameter" or, for constructors, "Class:parameter". "#" begins a comment.
	 */
	private void readEnums(List<ITypeBinding> types) {
		String file = System.getProperty("enums", "");
		if (!ENUMS || file.isEmpty()) return;
		Map<String, ITypeBinding> byName = new HashMap<>();
		for (ITypeBinding type : types) if (!type.isAnonymous() && !type.isLocal()) byName.put(type.getErasure().getQualifiedName(), type.getTypeDeclaration());
		List<String> lines;
		try {
			lines = Files.readAllLines(Path.of(file));
		} catch (IOException e) {
			throw new java.io.UncheckedIOException(e);
		}
		for (String line : lines) {
			String[] words = line.replaceAll("#.*", "").strip().split("\\s+");
			if (words[0].isEmpty()) continue;
			int dot = words[1].lastIndexOf('.');
			ITypeBinding constants = byName.get(words[1].substring(0, dot));
			String prefix = words[1].substring(dot + 1);
			if (constants == null) throw new IllegalArgumentException("Enum " + words[0] + ": no type " + words[1].substring(0, dot));
			List<IVariableBinding> members = Arrays.stream(constants.getDeclaredFields())
					.filter(f -> f.getName().startsWith(prefix) && Modifier.isPublic(f.getModifiers() | (constants.isInterface() ? Modifier.PUBLIC : 0)) && f.getConstantValue() instanceof Number)
					.sorted(Comparator.<IVariableBinding>comparingLong(f -> ((Number) f.getConstantValue()).longValue()).thenComparing(IVariableBinding::getName)).toList();
			if (members.isEmpty()) throw new IllegalArgumentException("Enum " + words[0] + ": no constants " + words[1] + "*");
			List<Use> uses = new ArrayList<>();
			for (int i = 2; i < words.length; i++) uses.addAll(uses(byName, words[i]));
			enums.add(new EnumOfConstants(words[0], prefix, constants, members, uses));
		}
	}

	private List<Use> uses(Map<String, ITypeBinding> byName, String word) {
		int colon = word.indexOf(':');
		String at = word.substring(0, colon), parameter = word.substring(colon + 1);
		ITypeBinding type = byName.get(at);
		String method = null;
		if (type == null) {
			method = at.substring(at.lastIndexOf('.') + 1);
			type = byName.get(at.substring(0, at.lastIndexOf('.')));
		}
		if (type == null || isGeneric(type)) throw new IllegalArgumentException("Enum: no type, or a generic one, for " + word);
		List<Use> uses = new ArrayList<>();
		for (IMethodBinding declared : type.getDeclaredMethods()) {
			if (method == null ? !declared.isConstructor() : !declared.getName().equals(method) || declared.isConstructor()) continue;
			int index = parameterNames.getOrDefault(declared.getMethodDeclaration().getKey(), List.of()).indexOf(parameter);
			if (index < 0 || !declared.getParameterTypes()[index].isPrimitive() || Modifier.isStatic(declared.getModifiers()) || declared.getTypeParameters().length > 0) continue;
			if (!Modifier.isPublic(declared.getModifiers()) && !type.isInterface()) continue;
			if (properties.setter(declared) != null) throw new IllegalArgumentException("Enum: " + word + " is a property");
			uses.add(new Use(declared, index));
		}
		if (uses.isEmpty()) throw new IllegalArgumentException("Enum: nothing takes " + word);
		return uses;
	}

	/** Whether the body uses something else than the parameter by the name "value". */
	private static boolean takesValue(MethodDeclaration node) {
		if (node.getBody() == null) return false;
		IVariableBinding parameter = ((SingleVariableDeclaration) node.parameters().getFirst()).resolveBinding();
		boolean[] takes = {false};
		node.getBody().accept(new ASTVisitor() {
			@Override
			public boolean visit(SimpleName name) {
				ASTNode at = name.getParent();
				boolean qualified = at instanceof FieldAccess f && f.getName() == name || at instanceof QualifiedName q && q.getName() == name;
				if (name.getIdentifier().equals("value") && !qualified && !(name.resolveBinding() instanceof IVariableBinding v && v.getKey().equals(parameter.getKey()))) takes[0] = true;
				return true;
			}
		});
		return takes[0];
	}

	private int seen(ITypeBinding type) {
		int level = typeVisibility.getOrDefault(type.getTypeDeclaration().getKey(), PUBLIC);
		return type.getDeclaringClass() == null ? level : Math.min(level, seen(type.getDeclaringClass()));
	}

	private boolean raise(ITypeBinding type, int level) {
		if (level <= INTERNAL) return false;
		boolean changed = false;
		if (type.isArray()) return raise(type.getElementType(), level);
		if (type.isWildcardType()) return type.getBound() != null && raise(type.getBound(), level);
		for (ITypeBinding argument : type.getTypeArguments()) changed |= raise(argument, level);
		for (ITypeBinding one = type.getTypeDeclaration(); one != null; one = one.getDeclaringClass()) {
			Integer now = typeVisibility.get(one.getKey());
			int to = level == PROTECTED && one.getDeclaringClass() != null && isGeneric(one.getDeclaringClass()) ? PUBLIC : level;
			if (now == null || now >= to) continue;
			typeVisibility.put(one.getKey(), to);
			changed = true;
		}
		return changed;
	}

	private static int visibility(int modifiers, boolean inInterface) {
		if (Modifier.isPublic(modifiers)) return PUBLIC;
		if (Modifier.isProtected(modifiers)) return PROTECTED;
		if (Modifier.isPrivate(modifiers)) return PRIVATE;
		return inInterface ? PUBLIC : INTERNAL;
	}

	private String root(IMethodBinding method) {
		String key = method.getMethodDeclaration().getKey();
		String at = key;
		while (groups.containsKey(at) && !groups.get(at).equals(at)) at = groups.get(at);
		if (!at.equals(key)) groups.put(key, at);
		return at;
	}

	private static List<ITypeBinding> allBases(ITypeBinding type) {
		List<ITypeBinding> all = new ArrayList<>();
		if (type.getSuperclass() != null) all.add(type.getSuperclass());
		Collections.addAll(all, type.getInterfaces());
		for (int i = 0; i < all.size(); i++) {
			ITypeBinding one = all.get(i);
			if (one.getSuperclass() != null && !all.contains(one.getSuperclass())) all.add(one.getSuperclass());
			for (ITypeBinding base : one.getInterfaces()) if (!all.contains(base)) all.add(base);
		}
		return all;
	}

	private static List<ITypeBinding> allInterfaces(ITypeBinding type) {
		return allBases(type).stream().filter(ITypeBinding::isInterface).toList();
	}

	private static boolean isObjectMethod(IMethodBinding method, String name, int parameters) {
		return method.getName().equals(name) && method.getParameterTypes().length == parameters && (parameters == 0 || qualified(method.getMethodDeclaration().getParameterTypes()[0]).equals("java.lang.Object"));
	}

	private static boolean isOfObject(IMethodBinding method) {
		return isObjectMethod(method, "equals", 1) || isObjectMethod(method, "hashCode", 0) || isObjectMethod(method, "toString", 0);
	}

	private static boolean overrides(IMethodBinding method, IMethodBinding other) {
		if (!method.getName().equals(other.getName()) || other.isConstructor() || Modifier.isStatic(other.getModifiers()) || Modifier.isPrivate(other.getModifiers())) return false;
		if (method.getParameterTypes().length != other.getParameterTypes().length) return false;
		if (qualified(other.getDeclaringClass()).equals("java.lang.Object") && !isOfObject(other)) return false;
		return method.overrides(other) || method.isSubsignature(other);
	}

	private static String qualified(ITypeBinding type) {
		return type.getErasure().getQualifiedName();
	}

	private static boolean isInInterface(ITypeBinding type) {
		return type.getDeclaringClass() != null && type.getDeclaringClass().isInterface();
	}

	private static boolean isGeneric(ITypeBinding type) {
		return type.getTypeDeclaration().getTypeParameters().length > 0;
	}

	private static boolean isStaticType(ITypeBinding type) {
		return type.isInterface() || type.isEnum() || Modifier.isStatic(type.getModifiers()) || isInInterface(type);
	}

	private static String simple(ITypeBinding type) {
		String name = type.getTypeDeclaration().getName();
		return name.contains("<") ? name.substring(0, name.indexOf('<')) : name;
	}

	private static String pascal(String name) {
		return Character.toUpperCase(name.charAt(0)) + name.substring(1);
	}

	private static String identifier(String name) {
		return KEYWORDS.contains(name) ? "@" + name : name;
	}

	/** What C# calls the type: an interface gets an I in front, unless the name is taken then. */
	private String typeName(ITypeBinding type) {
		ITypeBinding declaration = type.getTypeDeclaration();
		String name = simple(declaration);
		if (!INTERFACES || !declaration.isInterface() || declaration.isAnnotation() || !declaration.isFromSource() || declaration.isLocal()) return name;
		String prefixed = "I" + name;
		ITypeBinding outer = declaration.getDeclaringClass();
		boolean taken = INTERFACES_OF_NET.contains(prefixed) || (outer == null ? javaTypes.contains(namespace(declaration.getPackage().getName()) + "." + prefixed)
				: simple(outer).equals(prefixed) || Arrays.stream(outer.getTypeDeclaration().getDeclaredTypes()).anyMatch(nested -> simple(nested).equals(prefixed)));
		return taken ? name : prefixed;
	}

	/** An event of C# that stands for one method of the listener that "add" takes; "remove" is null where "add" returns what removes it. */
	private record Event(String name, IMethodBinding told, IMethodBinding add, IMethodBinding remove) {
	}

	/** The methods of a listener: an interface that is only told things, so that a handler of an event can take the place of each. Else nothing. */
	private static List<IMethodBinding> told(ITypeBinding listener) {
		ITypeBinding declaration = listener.getTypeDeclaration();
		if (!declaration.isInterface() || !declaration.isFromSource() || !declaration.getName().endsWith("Listener") || declaration.getTypeParameters().length > 0
				|| !Modifier.isPublic(declaration.getModifiers()) && !isInInterface(declaration)) return List.of();
		List<ITypeBinding> all = new ArrayList<>(allBases(declaration));
		all.addFirst(declaration);
		List<IMethodBinding> methods = new ArrayList<>();
		for (ITypeBinding type : all) {
			for (IMethodBinding method : type.getDeclaredMethods()) {
				if (Modifier.isStatic(method.getModifiers()) || isOfObject(method)) continue;
				if (!method.getReturnType().getName().equals("void") || method.getTypeParameters().length > 0) return List.of();
				if (methods.stream().noneMatch(m -> m.isSubsignature(method))) methods.add(method);
			}
		}
		return methods;
	}

	/** The events that a type gets: those of the listeners that it, and no base of its kind, can add and remove. */
	private List<Event> events(ITypeBinding type) {
		List<Event> events = new ArrayList<>();
		if (!EVENTS || type.isAnonymous() || type.isLocal() || type.isEnum() || !type.isFromSource()) return events;
		List<ITypeBinding> bases = new ArrayList<>(allBases(type));
		bases.removeIf(base -> base.isInterface() != type.isInterface());
		for (IMethodBinding add : type.getDeclaredMethods()) {
			if (!add.getName().matches("add\\w*Listener") || add.getParameterTypes().length != 1 || Modifier.isStatic(add.getModifiers())) continue;
			if (!Modifier.isPublic(add.getModifiers()) && !type.isInterface()) continue;
			if (bases.stream().anyMatch(base -> Arrays.stream(base.getDeclaredMethods()).anyMatch(m -> add.isSubsignature(m)))) continue;
			ITypeBinding listener = add.getParameterTypes()[0];
			IMethodBinding remove = null;
			if (add.getReturnType().getName().equals("void")) {
				List<ITypeBinding> all = new ArrayList<>(allBases(type));
				all.addFirst(type);
				String name = "remove" + add.getName().substring(3);
				remove = all.stream().flatMap(t -> Arrays.stream(t.getDeclaredMethods())).filter(m -> m.getName().equals(name) && m.getParameterTypes().length == 1
						&& m.getParameterTypes()[0].isEqualTo(listener)).findFirst().orElse(null);
				if (remove == null) continue;
			} else if (Arrays.stream(add.getReturnType().getDeclaredMethods()).noneMatch(m -> m.getName().equals("remove") && m.getParameterTypes().length == 0)) {
				continue;
			}
			for (IMethodBinding method : told(listener)) events.add(new Event(eventName(method), method, add, remove));
		}
		if (events.isEmpty()) return events;
		Set<String> taken = new HashSet<>();
		taken.add(typeName(type));
		List<ITypeBinding> all = new ArrayList<>(allBases(type));
		all.add(type);
		for (ITypeBinding one : all) {
			for (IMethodBinding method : one.getDeclaredMethods()) if (!method.isConstructor()) taken.add(methodName(method));
			for (IVariableBinding field : one.getDeclaredFields()) taken.add(fieldName(field));
			for (ITypeBinding nested : one.getDeclaredTypes()) taken.add(typeName(nested));
		}
		events.removeIf(event -> !taken.add(event.name()));
		return events;
	}

	/** "onRefsChanged" is the event "RefsChanged". */
	private String eventName(IMethodBinding told) {
		String name = told.getName();
		return pascal(name.length() > 2 && name.startsWith("on") && Character.isUpperCase(name.charAt(2)) ? name.substring(2) : name);
	}

	/** What C# calls the field. It depends on its type and the bases of that only, so that all conversions that see the type agree. */
	private String fieldName(IVariableBinding field) {
		IVariableBinding declaration = field.getVariableDeclaration();
		ITypeBinding type = declaration.getDeclaringClass();
		if (!CONSTANTS || type == null || !type.isFromSource()) return declaration.getName();
		return constants(type.getTypeDeclaration()).getOrDefault(declaration.getName(), declaration.getName());
	}

	private Map<String, String> constants(ITypeBinding type) {
		Map<String, String> known = constantNames.get(type.getKey());
		if (known != null) return known;
		Map<String, String> names = new HashMap<>();
		constantNames.put(type.getKey(), names);
		Set<String> taken = new HashSet<>(List.of("Equals", "GetHashCode", "ToString", "GetType", "Finalize", "MemberwiseClone", "ReferenceEquals"));
		if (type.isEnum()) taken.addAll(List.of("Name", "Ordinal", "CompareTo", "ValueOf", "Values", "Init", "Declaring", "All", "GetDeclaringClass"));
		List<ITypeBinding> all = new ArrayList<>(allBases(type));
		all.add(type);
		for (ITypeBinding one : all) {
			for (IMethodBinding method : one.getDeclaredMethods()) if (!method.isConstructor()) taken.add(methodName(method.getMethodDeclaration()));
			for (ITypeBinding nested : one.getDeclaredTypes()) taken.add(typeName(nested));
			for (IVariableBinding field : one.getDeclaredFields()) {
				taken.add(field.getName());
				if (one != type) taken.add(fieldName(field));
			}
			taken.add(typeName(one));
		}
		Map<String, List<String>> wanted = new HashMap<>();
		for (IVariableBinding field : type.getDeclaredFields()) {
			int modifiers = field.getModifiers();
			boolean constant = field.isEnumConstant() || type.isInterface() || Modifier.isStatic(modifiers) && Modifier.isFinal(modifiers);
			if (constant && CONSTANT.matcher(field.getName()).matches()) wanted.computeIfAbsent(constantCase(field.getName()), _ -> new ArrayList<>()).add(field.getName());
		}
		wanted.forEach((name, fields) -> {
			if (fields.size() == 1 && !taken.contains(name)) names.put(fields.getFirst(), name);
		});
		return names;
	}

	private static final Pattern CONSTANT = Pattern.compile("[A-Z][A-Z0-9]*(_[A-Z0-9]+)*");

	/** MAX_VALUE is MaxValue, SHA2_256 is Sha2_256: the line stays between two numbers. */
	private static String constantCase(String name) {
		StringBuilder all = new StringBuilder();
		for (String word : name.split("_")) {
			if (!all.isEmpty() && Character.isDigit(all.charAt(all.length() - 1)) && Character.isDigit(word.charAt(0))) all.append('_');
			all.append(word.charAt(0)).append(word.substring(1).toLowerCase(Locale.ROOT));
		}
		return all.toString();
	}

	/** The mark that keeps the name of Java for those who read fields by name. */
	private String javaName(IVariableBinding field) {
		return fieldName(field).equals(field.getName()) ? "" : "[Sharpen.JavaName(\"" + field.getName() + "\")] ";
	}

	/** The packages that are converted and their namespaces, the longest first. */
	private static final Map<String, String> ROOTS = new TreeMap<>(Comparator.comparingInt(String::length).reversed().thenComparing(Comparator.naturalOrder()));

	static {
		for (String root : System.getProperty("roots", "").split(",")) if (!root.isEmpty()) ROOTS.put(root.substring(0, root.indexOf('=')), root.substring(root.indexOf('=') + 1));
	}

	/** The packages that are written, with those below them, when the others are in an assembly that exists already. */
	private static final List<String> ONLY = Arrays.stream(System.getProperty("only", "").split(",")).filter(p -> !p.isEmpty()).toList();

	/** The styles of C# that a conversion takes unless -Dstyle.off names them. */
	static boolean on(String style) {
		return !Arrays.asList(System.getProperty("style.off", "").split(",")).contains(style);
	}

	static boolean isWritten(String name) {
		return ONLY.isEmpty() || ONLY.stream().anyMatch(p -> name.equals(p) || name.startsWith(p + "."));
	}

	/** Everything that is not converted belongs to the support library. */
	static String namespace(String name) {
		for (var root : ROOTS.entrySet()) {
			if (!name.equals(root.getKey()) && !name.startsWith(root.getKey() + ".")) continue;
			return root.getValue() + Arrays.stream(name.substring(root.getKey().length()).split("\\.")).filter(p -> !p.isEmpty()).map(p -> "." + pascal(p)).collect(Collectors.joining());
		}
		return "Sharpen";
	}


	private String methodName(IMethodBinding method) {
		if (isObjectMethod(method, "equals", 1)) return "Equals";
		if (isObjectMethod(method, "hashCode", 0)) return "GetHashCode";
		if (isObjectMethod(method, "toString", 0)) return "ToString";
		Properties.Property property = properties.getter(method) != null ? properties.getter(method) : properties.setter(method);
		if (property != null) return property.name();
		return methodNames.getOrDefault(root(method), pascal(method.getName()));
	}

	private static String indent(String text) {
		return text.isEmpty() ? text : text.lines().map(l -> l.isEmpty() ? l : "\t" + l).collect(Collectors.joining("\n", "", "\n"));
	}

	/** One class while it is translated. */
	private static final class Scope {
		final ITypeBinding type;
		final Scope parent;
		/** Whether there is an instance of the class around it. */
		boolean hasOuter;
		ASTNode node;
		final List<IVariableBinding> captured = new ArrayList<>();
		final List<String> members = new ArrayList<>(), shared = new ArrayList<>();
		/** By name: the declaration, the get accessor and the set accessor. */
		final Map<String, String[]> accessors = new LinkedHashMap<>();
		/** Runs before the body of each constructor. */
		final StringBuilder init = new StringBuilder(), forStatic = new StringBuilder();
		boolean inOrder;
		boolean isStatic;
		Set<String> memberNames, typeNames;

		Scope(ITypeBinding type, Scope parent, ASTNode node) {
			this.type = type;
			this.parent = parent;
			this.node = node;
		}

		List<String> sink() {
			return isStatic && isGeneric(type) ? shared : members;
		}
	}

	/** One file. */
	private final class File {
		private final CompilationUnit ast;
		private final String source, namespace;
		private final TreeMap<String, String> aliases = new TreeMap<>();
		private final Map<String, String> locals = new HashMap<>(), localClasses = new HashMap<>();
		private final Map<String, List<IVariableBinding>> localCaptures = new HashMap<>();
		private final TreeMap<Integer, Comment> comments = new TreeMap<>();
		private Scope scope;
		private ITypeBinding returns;
		private MethodDeclaration method;
		private int anonymous;

		File(Unit unit) {
			ast = unit.ast;
			source = unit.text;
			namespace = namespace(ast.getPackage().getName().getFullyQualifiedName());
			for (Object comment : ast.getCommentList()) comments.put(((Comment) comment).getStartPosition(), (Comment) comment);
		}

		String translate() {
			String header = comments(0, ast.getPackage().getStartPosition());
			comments(0, ast.types().isEmpty() ? source.length() : ((ASTNode) ast.types().getFirst()).getStartPosition());
			StringBuilder types = new StringBuilder();
			int from = 0;
			for (Object type : ast.types()) {
				AbstractTypeDeclaration declaration = (AbstractTypeDeclaration) type;
				if (declaration instanceof AnnotationTypeDeclaration) continue;
				List<String> into = new ArrayList<>();
				declare(declaration, comments(from, declaration.getName().getStartPosition()), into);
				for (String text : into) types.append("\n").append(text);
				for (EnumOfConstants group : enums)
					if (group.constants().getKey().equals(declaration.resolveBinding().getKey())) types.append("\n").append(enumeration(group));
				from = declaration.getStartPosition() + declaration.getLength();
			}
			StringBuilder all = new StringBuilder(header);
			if (types.isEmpty()) return all.toString();
			all.append("namespace " + namespace + ";\n\nusing Sharpen;\n");
			for (var alias : aliases.entrySet()) if (!alias.getValue().equals("Sharpen." + alias.getKey())) all.append("using " + alias.getKey() + " = " + alias.getValue() + ";\n");
			return all.append(types).toString();
		}

		private String comments(int from, int to) {
			StringBuilder all = new StringBuilder();
			for (Iterator<Comment> i = comments.subMap(from, true, to, false).values().iterator(); i.hasNext(); ) {
				Comment comment = i.next();
				String text = source.substring(comment.getStartPosition(), comment.getStartPosition() + comment.getLength());
				i.remove();
				if (XML_DOCS && comment instanceof Javadoc doc && doc.getParent() instanceof BodyDeclaration declaration) {
					all.append(documentation(text, declaration));
					continue;
				}
				if (text.startsWith("/**") && text.length() > 4) text = "/*" + text.substring(3);
				all.append(text.lines().map(l -> l.strip()).map(l -> l.startsWith("*") ? " " + l : l).collect(Collectors.joining("\n"))).append("\n");
			}
			return all.toString();
		}

		private String documentation(String text, BodyDeclaration declaration) {
			Map<String, IBinding> named = new HashMap<>();
			((Javadoc) declaration.getJavadoc()).accept(new ASTVisitor(true) {
				@Override
				public void preVisit(ASTNode node) {
					IBinding binding = node instanceof Name name ? name.resolveBinding() : node instanceof MethodRef ref ? ref.resolveBinding() : node instanceof MemberRef member ? member.resolveBinding() : null;
					if (binding != null) named.putIfAbsent(source.substring(node.getStartPosition(), node.getStartPosition() + node.getLength()).replaceAll("\\s*\n\\s*\\*?\\s*", " "), binding);
				}
			});
			List<String> parameters = new ArrayList<>(), typeParameters = new ArrayList<>();
			boolean returns = false;
			if (declaration instanceof MethodDeclaration m) {
				for (Object p : m.parameters()) parameters.add(((SingleVariableDeclaration) p).getName().getIdentifier());
				for (Object p : m.typeParameters()) typeParameters.add(((TypeParameter) p).getName().getIdentifier());
				returns = !m.isConstructor() && !m.getReturnType2().toString().equals("void");
			} else if (declaration instanceof TypeDeclaration type) {
				for (Object p : type.typeParameters()) typeParameters.add(((TypeParameter) p).getName().getIdentifier());
			}
			IMethodBinding method = declaration instanceof MethodDeclaration m ? m.resolveBinding() : null;
			boolean property = method != null && (properties.getter(method) != null || properties.setter(method) != null);
			return XmlDocs.render(text, new XmlDocs.Member(parameters, typeParameters, returns, property, reference -> cref(named.get(reference))));
		}

		/** What a cref of C# names the thing by, or null if it is not there for those who read the documentation. */
		private String cref(IBinding binding) {
			ITypeBinding type = binding instanceof ITypeBinding t ? t : binding instanceof IMethodBinding m ? m.getDeclaringClass() : binding instanceof IVariableBinding v && v.isField() ? v.getDeclaringClass() : null;
			if (type == null || type.isTypeVariable() || type.isArray() || type.isPrimitive() || type.isLocal() || type.isAnonymous() || type.isRecovered()) return null;
			ITypeBinding declaration = type.getTypeDeclaration();
			boolean ours = declaration.isFromSource();
			// What Java itself has is known by another name or not at all; exceptions are the ones that documentation names.
			if (!ours && !NAMED_EXCEPTIONS.contains(declaration.getQualifiedName())) return null;
			if (ours && (Modifier.isPrivate(declaration.getModifiers()) || Modifier.isPrivate(binding.getModifiers()))) return null;
			if (ours && !(binding instanceof ITypeBinding) && !Modifier.isPublic(binding.getModifiers()) && !Modifier.isProtected(binding.getModifiers()) && !declaration.isInterface()) return null;
			String name = type(declaration.getErasure()).replaceAll("<.*?>+", "");
			// The static members of a generic type are in a class without type parameters.
			if (declaration.getTypeParameters().length > 0 && (binding instanceof ITypeBinding || !Modifier.isStatic(binding.getModifiers()))) name += "{" + Arrays.stream(declaration.getTypeParameters()).map(ITypeBinding::getName).collect(Collectors.joining(",")) + "}";
			if (binding instanceof IMethodBinding method) {
				if (!ours || method.isConstructor()) return name;
				// What implements a method of Java's library may be known by another name there.
				for (ITypeBinding base : allBases(declaration))
					if (!base.getTypeDeclaration().isFromSource())
						for (IMethodBinding other : base.getDeclaredMethods()) if (overrides(method.getMethodDeclaration(), other)) return null;
				return name + "." + methodName(method.getMethodDeclaration());
			}
			if (binding instanceof IVariableBinding field) return ours ? name + "." + identifier(fieldName(field)) : name;
			return name;
		}

		private RuntimeException unknown(ASTNode node) {
			return new IllegalArgumentException(ast.getLineNumber(node.getStartPosition()) + ": " + node.getClass().getSimpleName() + " " + node);
		}

		// ---- types

		private String type(ITypeBinding type) {
			return type(type, "");
		}

		private String type(ITypeBinding type, String suffix) {
			if (type.isPrimitive()) return type.getName().equals("boolean") ? "bool" : type.getName();
			if (type.isArray()) return type(type.getElementType()) + "[]".repeat(type.getDimensions());
			if (type.isNullType()) return "object";
			if (type.isCapture()) type = type.getWildcard();
			if (type.isWildcardType()) return type(type.getBound() != null ? type.getBound() : type.getErasure());
			if (type.isTypeVariable()) return identifier(type.getName());
			if (type.isIntersectionType()) return type(type.getTypeBounds()[0]);
			if (type.isAnonymous()) return type(type.getInterfaces().length > 0 ? type.getInterfaces()[0] : type.getSuperclass());
			String known = TYPES.get(qualified(type));
			if (known != null) return known;
			return named(type, suffix) + arguments(type);
		}

		private String arguments(ITypeBinding type) {
			ITypeBinding[] parameters = type.getTypeDeclaration().getTypeParameters();
			if (parameters.length == 0) return "";
			ITypeBinding[] arguments = type.getTypeArguments();
			List<String> all = new ArrayList<>();
			for (int i = 0; i < parameters.length; i++) {
				if (arguments.length == 0) all.add(type.isGenericType() ? identifier(parameters[i].getName()) : type(parameters[i].getErasure()));
				else if (arguments[i].isWildcardType() && arguments[i].getBound() == null) all.add(type(parameters[i].getErasure()));
				else all.add(type(arguments[i]));
			}
			return "<" + String.join(", ", all) + ">";
		}

		/** The name without its own type arguments. */
		private String named(ITypeBinding type, String suffix) {
			ITypeBinding declaration = type.getTypeDeclaration();
			if (localClasses.containsKey(declaration.getKey())) return localClasses.get(declaration.getKey());
			ITypeBinding outer = type.getDeclaringClass();
			if (outer == null) return top(declaration, suffix);
			String before = isStaticType(declaration) ? plain(outer) : named(outer, "") + arguments(outer);
			return before + "." + (suffix.isEmpty() ? typeName(declaration) : simple(declaration) + suffix);
		}

		/** For static members: these of a generic class are in a class of the same name without parameters. */
		private String plain(ITypeBinding type) {
			String helper = HELPERS.get(qualified(type));
			if (helper != null) return top("Sharpen", helper, false);
			String known = TYPES.getOrDefault(qualified(type), "");
			if (known.startsWith("Sharpen.")) return top("Sharpen", known.substring("Sharpen.".length()), false);
			return named(type.getTypeDeclaration().getErasure(), "");
		}

		private String top(ITypeBinding type, String suffix) {
			return top(namespace(type.getPackage().getName()), suffix.isEmpty() ? typeName(type) : simple(type) + suffix, isGeneric(type));
		}

		private String top(String in, String name, boolean generic) {
			String full = in + "." + name;
			boolean hidden = !in.equals(namespace) && namespaces.getOrDefault(namespace, Set.of()).contains(name);
			for (Scope at = scope; at != null && !hidden; at = at.parent) {
				if (at.memberNames == null) names(at);
				hidden = (at.memberNames.contains(name) || at.typeNames.contains(name)) && !(typeName(at.type).equals(name) && in.equals(namespace));
			}
			if (hidden) return "global::" + full;
			if (in.equals(namespace)) return name;
			if (generic) return in.equals("Sharpen") ? name : "global::" + full;
			String known = aliases.putIfAbsent(name, full);
			return known == null || known.equals(full) ? name : "global::" + full;
		}

		private void names(Scope of) {
			of.memberNames = new HashSet<>();
			of.typeNames = new HashSet<>();
			List<ITypeBinding> all = new ArrayList<>(allBases(of.type));
			all.add(of.type);
			for (ITypeBinding type : all) {
				for (IMethodBinding method : type.getDeclaredMethods()) if (!method.isConstructor()) of.memberNames.add(methodName(method));
				for (IVariableBinding field : type.getDeclaredFields()) of.memberNames.add(fieldName(field));
				for (ITypeBinding nested : type.getDeclaredTypes()) of.typeNames.add(typeName(nested));
				for (Event event : events(type)) of.memberNames.add(event.name());
			}
		}

		private String constraints(ITypeBinding[] parameters) {
			StringBuilder all = new StringBuilder();
			for (ITypeBinding parameter : parameters) {
				List<String> bounds = Arrays.stream(parameter.getTypeBounds()).map(this::type).filter(b -> !b.equals("object")).toList();
				if (!bounds.isEmpty()) all.append(" where " + identifier(parameter.getName()) + " : " + String.join(", ", bounds));
			}
			return all.toString();
		}

		private String parameters(ITypeBinding[] parameters) {
			return parameters.length == 0 ? "" : "<" + Arrays.stream(parameters).map(p -> identifier(p.getName())).collect(Collectors.joining(", ")) + ">";
		}

		/** A parameter that an interface only gives back: IoResource of Path is also one of object. */
		private String variant(ITypeBinding type) {
			ITypeBinding[] parameters = type.getTypeParameters();
			Set<Integer> given = given(type);
			return parameters.length == 0 ? "" : "<" + IntStream.range(0, parameters.length).mapToObj(i -> (given.contains(i) ? "out " : "") + identifier(parameters[i].getName())).collect(Collectors.joining(", ")) + ">";
		}

		private final Set<String> asked = new HashSet<>();
		private static final Map<String, Set<Integer>> GIVEN = new java.util.concurrent.ConcurrentHashMap<>();

		/** The parameters of an interface that it only gives back. */
		private Set<Integer> given(ITypeBinding type) {
			if (!type.isFromSource()) return Set.of();
			Set<Integer> known = GIVEN.get(type.getKey());
			if (known != null) return known;
			// An interface that speaks of itself: only what is certain without it.
			if (!asked.add(type.getKey())) return Set.of();
			ITypeBinding[] parameters = type.getTypeParameters();
			Set<Integer> given = new HashSet<>();
			if (type.isAnnotation() || type.getFunctionalInterfaceMethod() != null && type.getFunctionalInterfaceMethod().getParameterTypes().length > 0 && parameters.length > 1) {
				asked.remove(type.getKey());
				return given;
			}
			for (int i = 0; i < parameters.length; i++) {
				String key = parameters[i].getKey();
				boolean good = Arrays.stream(type.getInterfaces()).allMatch(t -> isGiven(t, key, true));
				boolean used = Arrays.stream(type.getInterfaces()).anyMatch(t -> mentions(t, key));
				for (IMethodBinding method : type.getDeclaredMethods()) {
					if (Modifier.isStatic(method.getModifiers()) || Modifier.isPrivate(method.getModifiers())) continue;
					good &= isGiven(method.getReturnType(), key, true) && Arrays.stream(method.getParameterTypes()).allMatch(t -> isGiven(t, key, false)) && Arrays.stream(method.getTypeParameters()).noneMatch(t -> Arrays.stream(t.getTypeBounds()).anyMatch(b -> mentions(b, key)));
					used |= mentions(method.getReturnType(), key);
				}
				if (good && used) given.add(i);
			}
			asked.remove(type.getKey());
			if (asked.isEmpty()) GIVEN.put(type.getKey(), given);
			return given;
		}

		private static boolean mentions(ITypeBinding type, String parameter) {
			return type.getKey().equals(parameter) || type.isArray() && mentions(type.getElementType(), parameter) || type.isWildcardType() && type.getBound() != null && mentions(type.getBound(), parameter)
					|| Arrays.stream(type.getTypeArguments()).anyMatch(t -> mentions(t, parameter));
		}

		private boolean isGiven(ITypeBinding type, String parameter, boolean back) {
			if (!mentions(type, parameter) || TYPES.containsKey(qualified(type))) return true;
			if (type.isTypeVariable()) return back;
			if (!type.isParameterizedType() || !type.isInterface()) return false;
			String name = qualified(type);
			Set<Integer> given = VARIANT.contains(name) ? Set.of(0) : given(type.getTypeDeclaration());
			boolean direction = name.equals("java.util.Comparator") || name.equals("java.lang.Comparable") ? !back : back;
			ITypeBinding[] all = type.getTypeArguments();
			return IntStream.range(0, all.length).allMatch(i -> !mentions(all[i], parameter) || given.contains(i) && isGiven(all[i], parameter, direction));
		}

		// ---- declarations of types

		private void declare(AbstractTypeDeclaration node, String comment, List<String> into) {
			ITypeBinding type = node.resolveBinding();
			Scope own = new Scope(type, scope, node);
			own.hasOuter = !isStaticType(type) && type.isNested() && (!type.isLocal() || !scope.isStatic);
			if (type.isLocal()) own.captured.addAll(localCaptures.get(type.getKey()));
			scope = own;
			MethodDeclaration savedMethod = method;
			String name = type.isLocal() ? localClasses.get(type.getKey()) : typeName(type);
			List<BodyDeclaration> body = new ArrayList<>(node.bodyDeclarations());
			int from = node.getName().getStartPosition();
			if (node instanceof EnumDeclaration declaration) {
				List<String> constants = new ArrayList<>();
				scope.isStatic = true;
				for (Object o : declaration.enumConstants()) {
					EnumConstantDeclaration constant = (EnumConstantDeclaration) o;
					String id = constant.getName().getIdentifier();
					String create = constant.getAnonymousClassDeclaration() != null
							? anonymous(constant.getAnonymousClassDeclaration(), constant.resolveConstructorBinding(), constant.arguments(), null)
							: "new " + name + "(" + String.join(", ", arguments(constant.arguments(), constant.resolveConstructorBinding())) + ")";
					IVariableBinding variable = constant.resolveVariable();
					String called = identifier(fieldName(variable));
					scope.members.add(comments(from, constant.getName().getStartPosition()) + javaName(variable) + "public static readonly " + name + " " + called + " = (" + name + ")" + create + ".Init(\"" + id + "\", " + constants.size() + ");\n");
					constants.add(called);
					from = constant.getStartPosition() + constant.getLength();
				}
				scope.members.add("private static readonly " + name + "[] values_ = { " + String.join(", ", constants) + " };\n");
				scope.members.add("public static " + name + "[] Values() {\n\treturn (" + name + "[])values_.Clone();\n}\n");
				scope.members.add("public static " + name + " ValueOf(string name) {\n\treturn (" + name + ")Sharpen.Enum.ValueOf(typeof(" + name + "), name);\n}\n");
				scope.isStatic = false;
			}
			String text = body(name, type, body, from, node.getStartPosition() + node.getLength());
			boolean isInterface = type.isInterface();
			String added = (isInterface && AWAIT ? awaiter(type) : "") + (EVENTS ? eventMembers(type) + handlers(type) : "") + enumConstructors(type);
			if (!added.isEmpty()) text += indent(added);
			boolean hasAbstract = type.isEnum() && Arrays.stream(type.getDeclaredMethods()).anyMatch(m -> Modifier.isAbstract(m.getModifiers()));
			String kind = isInterface ? "interface " : (Modifier.isAbstract(type.getModifiers()) || hasAbstract ? "abstract " : Modifier.isFinal(type.getModifiers()) && !type.isEnum() ? "sealed " : "") + "class ";
			String visible = VISIBILITY[typeVisibility.getOrDefault(type.getKey(), INTERNAL)] + " ";
			String[] head = beforeBase(type, name, bases(type), text);
			text = head[2];
			StringBuilder all = new StringBuilder(comment);
			if (!name.equals(type.isLocal() ? name : simple(type))) all.append("[Sharpen.JavaName(\"" + simple(type) + "\")]\n");
			all.append(visible + kind + name + (isInterface ? variant(type) : parameters(type.getTypeParameters())) + head[0] + head[1] + constraints(type.getTypeParameters()) + " {\n" + text + "}\n");
			List<String> shared = own.shared;
			scope = own.parent;
			method = savedMethod;
			into.add(all.toString());
			if (!shared.isEmpty()) into.add(visible + "static class " + name + " {\n" + indent(String.join("\n", shared)) + "}\n");
			if (isInterface && type.getFunctionalInterfaceMethod() != null) into.add(forLambda(type, visible, name));
		}

		/**
		 * The parameters of a primary constructor, the list of bases and the body: as they were, or, for a class that the base calls while it is made,
		 * with the one constructor turned into a primary one, whose fields are set before the base runs.
		 */
		private String[] beforeBase(ITypeBinding type, String name, String bases, String body) {
			String called = early.get(type.getKey());
			if (called == null) return new String[] {"", bases, body};
			Matcher made = Pattern.compile("(?m)^\t(?:public|private|internal|protected internal) " + Pattern.quote(name) + "\\((.*)\\) : base\\((.*)\\) \\{\n(?:\t\tthis\\.\\w+ = \\w+;\n)*\t\\}\n\n?").matcher(body);
			String first = " : " + base(type.getSuperclass());
			if (!made.find() || !bases.startsWith(first) || body.contains("\t" + name + "(") && body.indexOf(" " + name + "(") != body.lastIndexOf(" " + name + "(")) {
				System.out.println("Called before the instance around it is known: " + called);
				return new String[] {"", bases, body};
			}
			String rest = body.substring(0, made.start()) + body.substring(made.end());
			rest = rest.replaceAll("(?m)^(\tinternal readonly .+) (outer_|val_\\w+);$", "$1 $2 = $2;");
			return new String[] {"(" + made.group(1) + ")", first + "(" + made.group(2) + ")" + bases.substring(first.length()), rest};
		}

		/**
		 * For a future that tells listeners when it is done, what "await" needs. Such a future is an interface F&lt;T&gt; with addListener(L&lt;T&gt;), where L
		 * calls a function with the T. An interface for one kind of result, which also has verify(), gives what that returns, or throws.
		 */
		private String awaiter(ITypeBinding type) {
			List<ITypeBinding> all = new ArrayList<>(allBases(type));
			all.add(type);
			for (ITypeBinding base : all) {
				ITypeBinding declaration = base.getTypeDeclaration();
				if (!declaration.isFromSource() || declaration.getTypeParameters().length != 1) continue;
				for (IMethodBinding add : declaration.getDeclaredMethods()) {
					if (!add.getName().equals("addListener") || add.getParameterTypes().length != 1) continue;
					ITypeBinding listener = add.getParameterTypes()[0];
					IMethodBinding told = listener.getFunctionalInterfaceMethod();
					if (told == null || told.getParameterTypes().length != 1 || !told.getParameterTypes()[0].isTypeVariable() || !listener.getTypeDeclaration().isFromSource()) continue;
					boolean itself = declaration.getKey().equals(type.getTypeDeclaration().getKey());
					if (!itself && (base.getTypeArguments().length != 1 || !base.getTypeArguments()[0].getTypeDeclaration().getKey().equals(type.getTypeDeclaration().getKey()))) continue;
					String future = itself ? declaration.getTypeParameters()[0].getName() : type(type), result = future, take = "future => future";
					if (!itself) {
						IMethodBinding verify = null;
						for (ITypeBinding at : all) for (IMethodBinding method : at.getDeclaredMethods()) if (verify == null && method.getName().equals("verify") && method.getParameterTypes().length == 0) verify = method;
						if (verify == null) return "";
						result = type(verify.getReturnType());
						take = "future => future." + methodName(verify) + "()";
					}
					String lambda = named(listener.getTypeDeclaration().getErasure(), "Lambda") + "<" + future + ">";
					return "\n/// <summary>Waits until the future is done" + (itself ? "." : ", and throws if it has failed.") + "</summary>\npublic " + (itself ? "" : "new ")
							+ "System.Runtime.CompilerServices.TaskAwaiter<" + result + "> GetAwaiter() => Sharpen.Awaiting.Of<" + future + ", " + result + ">(done => " + methodName(add) + "(new " + lambda + "(done)), " + take + ");\n";
				}
			}
			return "";
		}

		/** The parameters of a method with one of them as the enum, and what to pass on for them. */
		private String[] taking(EnumOfConstants group, Use use) {
			IMethodBinding method = use.method().getMethodDeclaration();
			List<String> names = parameterNames.get(method.getKey()), declared = new ArrayList<>(), passed = new ArrayList<>();
			for (int i = 0; i < method.getParameterTypes().length; i++) {
				ITypeBinding parameter = method.getParameterTypes()[i];
				String name = identifier(names.get(i)), params = method.isVarargs() && i == method.getParameterTypes().length - 1 ? "params " : "";
				String enumeration = top(namespace(group.constants().getPackage().getName()), group.name(), false);
				declared.add(params + (i == use.parameter() ? enumeration : type(parameter)) + " " + name);
				passed.add(i == use.parameter() ? "(" + type(parameter) + ")" + name : name);
			}
			return new String[] {String.join(", ", declared), String.join(", ", passed)};
		}

		private String enumeration(EnumOfConstants group) {
			String underlying = type(group.members().getFirst().getType());
			StringBuilder all = new StringBuilder("/// <summary>The constants " + group.prefix() + "* of Java.</summary>\npublic enum " + group.name()
					+ (underlying.equals("int") ? "" : " : " + underlying) + " {\n");
			for (IVariableBinding member : group.members()) {
				String rest = member.getName().substring(group.prefix().length());
				long value = ((Number) member.getConstantValue()).longValue();
				all.append("\t/// <summary>" + member.getName() + "</summary>\n\t" + constantCase(rest.isEmpty() || Character.isDigit(rest.charAt(0)) ? member.getName() : rest)
						+ " = " + (underlying.equals("byte") ? value & 0xff : value) + ",\n");
			}
			all.append("}\n");
			StringBuilder extensions = new StringBuilder();
			for (Use use : group.uses()) {
				IMethodBinding method = use.method().getMethodDeclaration();
				if (method.isConstructor()) continue;
				String[] parameters = taking(group, use);
				extensions.append("\t/// <summary>As the method that takes the number.</summary>\n\tpublic static " + (method.getReturnType().getName().equals("void") ? "void" : type(method.getReturnType()))
						+ " " + methodName(method) + "(this " + type(method.getDeclaringClass()) + " self, " + parameters[0] + ") => self." + methodName(method) + "(" + parameters[1] + ");\n");
			}
			if (!extensions.isEmpty()) all.append("\npublic static class " + group.name() + "Extensions {\n" + extensions + "}\n");
			return all.toString();
		}

		/** A constructor cannot be added from outside, so those that take an enum are members. */
		private String enumConstructors(ITypeBinding type) {
			StringBuilder all = new StringBuilder();
			for (EnumOfConstants group : enums)
				for (Use use : group.uses()) {
					if (!use.method().isConstructor() || !use.method().getDeclaringClass().getKey().equals(type.getKey())) continue;
					String[] parameters = taking(group, use);
					all.append("\n/// <summary>As the constructor that takes the number.</summary>\npublic " + typeName(type) + "(" + parameters[0] + ") : this(" + parameters[1] + ") { }\n");
				}
			return all.toString();
		}

		private String handler(IMethodBinding told) {
			List<String> types = Arrays.stream(told.getParameterTypes()).map(this::type).toList();
			return "System.Action" + (types.isEmpty() ? "" : "<" + String.join(", ", types) + ">");
		}

		/** The events of a type, each of which adds a listener that calls the handler. */
		private String eventMembers(ITypeBinding type) {
			StringBuilder all = new StringBuilder();
			for (Event event : events(type)) {
				String listener = type(event.add().getParameterTypes()[0]), add = methodName(event.add());
				String listen = "var listener = new " + listener + ".Handlers { When" + event.name() + " = value };\n\t\t"
						+ (event.remove() == null ? "return " + add + "(listener).Remove;" : add + "(listener);\n\t\treturn () => " + methodName(event.remove()) + "(listener);");
				all.append("\n/// <summary>Raised where <see cref=\"" + add + "\"/> would tell a listener.</summary>\n" + (type.isInterface() ? "" : "public ") + "event " + handler(event.told()) + " " + event.name()
						+ " {\n\tadd => Sharpen.Events.Add(this, \"" + event.name() + "\", value, () => {\n\t\t" + listen + "\n\t});\n\tremove => Sharpen.Events.Remove(this, \"" + event.name() + "\", value);\n}\n");
			}
			return all.toString();
		}

		/** For a listener, a class that calls what it was given, so that only what one cares about has to be written. */
		private String handlers(ITypeBinding type) {
			List<IMethodBinding> methods = told(type);
			if (methods.isEmpty() || !type.isInterface()) return "";
			StringBuilder members = new StringBuilder();
			Set<String> names = new HashSet<>();
			for (IMethodBinding method : methods) {
				String field = "When" + eventName(method), called = methodName(method);
				if (!names.add(field)) return "";
				ITypeBinding[] types = method.getParameterTypes();
				String parameters = IntStream.range(0, types.length).mapToObj(i -> type(types[i]) + " a" + i).collect(Collectors.joining(", "));
				String arguments = IntStream.range(0, types.length).mapToObj(i -> "a" + i).collect(Collectors.joining(", "));
				members.append("\tpublic " + handler(method) + " " + field + " { get; set; }\n\tpublic void " + called + "(" + parameters + ") => " + field + "?.Invoke(" + arguments + ");\n");
			}
			return "\n/// <summary>A listener that calls what it is given.</summary>\npublic sealed class Handlers : " + type(type) + " {\n" + members + "}\n";
		}

		/** A class that calls a function, as an interface cannot be written as one in C#. */
		private String forLambda(ITypeBinding type, String visible, String name) {
			IMethodBinding method = type.getFunctionalInterfaceMethod();
			String generic = parameters(type.getTypeParameters()), result = type(method.getReturnType());
			List<String> types = Arrays.stream(method.getParameterTypes()).map(this::type).toList();
			String list = signature(method, new ArrayList<>());
			String names = IntStream.range(0, types.size()).mapToObj(i -> isOpen(method.getParameterTypes()[i]) ? copied("a" + i, method.getParameterTypes()[i]) : "a" + i).collect(Collectors.joining(", "));
			List<String> of = new ArrayList<>(types);
			if (!result.equals("void")) of.add(result);
			String function = "System." + (result.equals("void") ? "Action" : "Func") + (of.isEmpty() ? "" : "<" + String.join(", ", of) + ">");
			if (properties.getter(method) != null)
				return visible + "sealed class " + simple(type) + "Lambda" + generic + "(" + function + " body) : " + name + generic + constraints(type.getTypeParameters()) + " {\n\tpublic " + result + " " + methodName(method) + " => body();\n}\n";
			return visible + "sealed class " + simple(type) + "Lambda" + generic + "(" + function + " body) : " + name + generic + constraints(type.getTypeParameters()) + " {\n\tpublic " + result + " " + methodName(method) + methodParameters(method, false) + list + methodParameters(method, true) + " {\n\t\t"
					+ (result.equals("void") ? "" : "return ") + "body(" + names + ");\n\t}\n}\n";
		}

		private String base(ITypeBinding type) {
			return switch (qualified(type)) {
				case "java.lang.RuntimeException" -> "Sharpen.RuntimeException";
				case "java.lang.Error" -> "Sharpen.Error";
				default -> type(type);
			};
		}

		private String bases(ITypeBinding type) {
			List<String> all = new ArrayList<>();
			if (type.isEnum() && !type.isAnonymous()) all.add("Sharpen.Enum");
			else if (type.getSuperclass() != null && !qualified(type.getSuperclass()).equals("java.lang.Object")) all.add(base(type.getSuperclass()));
			for (ITypeBinding base : type.getInterfaces()) if (!qualified(base).equals("java.io.Serializable") && !qualified(base).equals("java.lang.Cloneable")) all.add(type(base));
			// A default method that the class now has itself is taken from the class only if the class names the interface again.
			if (!type.isInterface() && type.getSuperclass() != null) {
				for (ITypeBinding base : allInterfaces(type.getSuperclass()))
					for (IMethodBinding method : base.getDeclaredMethods())
						if (Modifier.isDefault(method.getModifiers()))
							for (IMethodBinding own : type.getDeclaredMethods())
								if (overrides(own, method) && overridden(own) == null && !all.contains(type(base))) all.add(type(base));
			}
			return all.isEmpty() ? "" : " : " + String.join(", ", all);
		}

		private String body(String name, ITypeBinding type, List<BodyDeclaration> body, int from, int end) {
			// The constructors come last, when it is known what has to run in each.
			List<MethodDeclaration> constructors = new ArrayList<>();
			Map<MethodDeclaration, String> before = new HashMap<>();
			int constructorAt = -1;
			StringBuilder forStatic = scope.forStatic;
			// What is set after a static block may need it, so that then all is set in the static constructor, in the order of the text.
			scope.inOrder = body.stream().anyMatch(b -> b instanceof Initializer && Modifier.isStatic(b.getModifiers()));
			for (BodyDeclaration member : body) {
				String comment = comments(from, member instanceof MethodDeclaration m ? m.getName().getStartPosition() : member instanceof AbstractTypeDeclaration t ? t.getName().getStartPosition()
						: member instanceof FieldDeclaration f ? ((ASTNode) f.fragments().getFirst()).getStartPosition() : member.getStartPosition() + 1);
				from = member.getStartPosition() + member.getLength();
				scope.isStatic = Modifier.isStatic(member.getModifiers()) || type.isInterface() && !(member instanceof MethodDeclaration) || member instanceof AbstractTypeDeclaration t && isStaticType(t.resolveBinding());
				switch (member) {
					case AnnotationTypeDeclaration _ -> {}
					case AbstractTypeDeclaration nested -> {
						List<String> into = scope.sink();
						declare(nested, comment, into);
					}
					case FieldDeclaration field -> field(field, comment);
					case Initializer initializer -> {
						names(initializer);
						String text = block(initializer.getBody());
						if (scope.isStatic) forStatic.append(text);
						else scope.init.append(text);
					}
					case MethodDeclaration declaration -> {
						if (declaration.isConstructor()) {
							constructors.add(declaration);
							before.put(declaration, comment);
							if (constructorAt < 0) constructorAt = scope.members.size();
						} else method(declaration, comment);
					}
					default -> throw unknown(member);
				}
			}
			scope.isStatic = false;
			bridges(type);
			for (int i = 0; i < scope.members.size(); i++)
				if (scope.members.get(i).startsWith("\0")) scope.members.set(i, property(scope.accessors.get(scope.members.get(i).substring(1))));
			if (!forStatic.isEmpty()) (isGeneric(type) ? scope.shared : scope.members).add("static " + name + "() {\n" + indent(forStatic.toString()) + "}\n");
			List<String> made = new ArrayList<>();
			if (!type.isInterface() && !type.isAnonymous()) {
				for (MethodDeclaration constructor : constructors) made.add(constructor(name, constructor, before.get(constructor)));
				if (constructors.isEmpty() && (scope.hasOuter || !scope.captured.isEmpty() || !scope.init.isEmpty()))
					made.add((Modifier.isAbstract(type.getModifiers()) ? "protected internal " : "public ") + name + "(" + String.join(", ", hiddenParameters()) + ")" + superCall(List.of(), null) + " {\n" + indent(start()) + "}\n");
				scope.members.addAll(constructorAt < 0 ? scope.members.size() : constructorAt, made);
			}
			if (!scope.init.isEmpty()) scope.members.add("private void Init_() {\n" + indent(scope.init.toString()) + "}\n");
			for (IVariableBinding variable : scope.captured) scope.members.add("internal readonly " + type(variable.getType()) + " val_" + variable.getName() + ";\n");
			if (scope.hasOuter) scope.members.add("internal readonly " + outerType(scope) + " outer_;\n");
			comments(from, end);
			return indent(String.join("\n", scope.members));
		}

		/** A property of its declaration and accessors, as short as they allow. */
		private String property(String[] parts) {
			String get = parts[1], set = parts[2];
			if (parts[3] != null && !parts[0].contains("///")) parts[0] = parts[3] + parts[0];
			if (set == null && get.matches("get \\{\n\treturn [^\n]*;\n\\}")) return parts[0] + " => " + get.substring("get {\n\treturn ".length(), get.length() - 2) + "\n";
			if (get.equals("get;") && (set == null || set.equals("set;"))) return parts[0] + " { get;" + (set == null ? "" : " set;") + " }\n";
			return parts[0] + " {\n" + indent(get + "\n" + (set == null ? "" : set + "\n")) + "}\n";
		}

		private String outerType(Scope of) {
			ITypeBinding type = of.parent.type;
			return type.isAnonymous() ? localClasses.get(type.getKey()) + arguments(type) : type(type);
		}

		private List<String> hiddenParameters() {
			List<String> all = new ArrayList<>();
			if (scope.hasOuter) all.add(outerType(scope) + " outer_");
			for (IVariableBinding variable : scope.captured) all.add(type(variable.getType()) + " val_" + variable.getName());
			return all;
		}

		/** The first statements of a constructor. */
		private String start() {
			StringBuilder all = new StringBuilder();
			if (scope.hasOuter) all.append("this.outer_ = outer_;\n");
			for (IVariableBinding variable : scope.captured) all.append("this.val_" + variable.getName() + " = val_" + variable.getName() + ";\n");
			if (!scope.init.isEmpty()) all.append("Init_();\n");
			return all.toString();
		}

		private String superCall(List<String> arguments, String outer) {
			List<String> all = new ArrayList<>();
			ITypeBinding base = scope.type.getSuperclass();
			if (outer != null) all.add(outer);
			else if (base != null && base.isNested() && !isStaticType(base) && !base.isLocal()) all.add(instance(base.getDeclaringClass(), scope.parent, "outer_"));
			all.addAll(arguments);
			return all.isEmpty() ? "" : " : base(" + String.join(", ", all).replace("this.outer_", "outer_") + ")";
		}

		private String constructor(String name, MethodDeclaration node, String comment) {
			IMethodBinding binding = node.resolveBinding();
			method = node;
			returns = null;
			names(node);
			List<String> parameters = hiddenParameters();
			parameters.addAll(declared(node));
			String call = null;
			List<?> statements = node.getBody().statements();
			int skip = 0;
			boolean start = true;
			if (!statements.isEmpty() && statements.getFirst() instanceof ConstructorInvocation first) {
				List<String> all = new ArrayList<>();
				if (scope.hasOuter) all.add("outer_");
				for (IVariableBinding variable : scope.captured) all.add("val_" + variable.getName());
				scope.isStatic = true;
				all.addAll(arguments(first.arguments(), first.resolveConstructorBinding()));
				scope.isStatic = false;
				call = " : this(" + String.join(", ", all).replace("this.outer_", "outer_") + ")";
				skip = 1;
				start = false;
			} else if (!statements.isEmpty() && statements.getFirst() instanceof SuperConstructorInvocation first) {
				scope.isStatic = !scope.hasOuter;
				call = superCall(created(first.resolveConstructorBinding(), first.arguments()), first.getExpression() == null ? null : expression(first.getExpression()));
				scope.isStatic = false;
				skip = 1;
			} else call = superCall(List.of(), null);
			int level = visibility(node.getModifiers(), false);
			if (level == PRIVATE && (scope.type.isNested() || isGeneric(scope.type) || scope.type.isEnum())) level = INTERNAL;
			String text = (start ? start() : "") + statements(statements.subList(skip, statements.size()), node.getBody());
			return comment + VISIBILITY[level] + " " + name + "(" + String.join(", ", parameters) + ")" + call + " {\n" + indent(text) + "}\n";
		}

		private List<String> declared(MethodDeclaration node) {
			List<String> all = new ArrayList<>();
			int wildcards = 0;
			for (Object o : node.parameters()) {
				SingleVariableDeclaration parameter = (SingleVariableDeclaration) o;
				IVariableBinding variable = parameter.resolveBinding();
				String type = type(variable.getType());
				if (!node.isConstructor() && isOpen(variable.getType())) {
					type = opened(variable.getType(), wildcards);
					wildcards += free(variable.getType());
				}
				all.add((parameter.isVarargs() ? "params " : "") + type + " " + local(variable));
			}
			return all;
		}

		/** Java accepts a List of a subclass, for which C# needs a type parameter. */
		private boolean isOpen(ITypeBinding type) {
			if (!type.isParameterizedType() || type.getTypeArguments().length == 0 || TYPES.containsKey(qualified(type)) || qualified(type).startsWith("java.util.function.")) return false;
			if (VARIANT.contains(qualified(type)) || type.getTypeDeclaration().getFunctionalInterfaceMethod() != null) return false;
			Set<Integer> given = type.isInterface() ? given(type.getTypeDeclaration()) : Set.of();
			return IntStream.range(0, type.getTypeArguments().length).anyMatch(i -> isFree(type.getTypeArguments()[i]) && !given.contains(i));
		}

		/** A wildcard over a parameter of the method itself is that parameter: the arguments are made to fit. */
		private boolean isFree(ITypeBinding argument) {
			return argument.isWildcardType() && (argument.getBound() == null || argument.isUpperbound() && !(argument.getBound().isTypeVariable() && argument.getBound().getDeclaringMethod() != null));
		}

		private int free(ITypeBinding type) {
			return (int) Arrays.stream(type.getTypeArguments()).filter(this::isFree).count();
		}

		private String opened(ITypeBinding type, int number) {
			List<String> all = new ArrayList<>();
			for (ITypeBinding argument : type.getTypeArguments()) all.add(isFree(argument) ? "T" + number++ + "_" : type(argument));
			return named(type, "") + "<" + String.join(", ", all) + ">";
		}

		private boolean hasOpen(IMethodBinding method) {
			return !method.isConstructor() && Arrays.stream(method.getMethodDeclaration().getParameterTypes()).anyMatch(this::isOpen);
		}

		private String methodParameters(IMethodBinding method, boolean constraints) {
			List<String> names = new ArrayList<>(), bounds = new ArrayList<>();
			for (ITypeBinding parameter : method.getTypeParameters()) names.add(identifier(parameter.getName()));
			String all = constraints(method.getTypeParameters());
			if (!method.isConstructor())
				for (ITypeBinding type : method.getParameterTypes()) {
					if (!isOpen(type)) continue;
					ITypeBinding[] arguments = type.getTypeArguments();
					for (int i = 0; i < arguments.length; i++) {
					if (!isFree(arguments[i])) continue;
					String name = "T" + (names.size() - method.getTypeParameters().length) + "_";
					names.add(name);
					ITypeBinding bound = arguments[i].getBound();
					if (bound == null) bound = type.getTypeDeclaration().getTypeParameters()[i].getErasure();
					String text = type(bound);
					if (text.equals("object")) continue;
					if (bound.isInterface() && !qualified(bound).equals("java.nio.file.Path")) text = "class, " + text;
					if (!text.endsWith("?") && !text.equals("string")) bounds.add(" where " + name + " : " + text);
					}
				}
			if (constraints) return all + String.join("", bounds);
			return names.isEmpty() ? "" : "<" + String.join(", ", names) + ">";
		}

		/** The method of a base class that this one overrides. */
		private IMethodBinding overridden(IMethodBinding method) {
			for (ITypeBinding base = method.getDeclaringClass().getSuperclass(); base != null; base = base.getSuperclass()) {
				for (IMethodBinding other : base.getDeclaredMethods()) if (overrides(method, other)) return other;
				for (IMethodBinding stub : stubs(base)) if (overrides(method, stub)) return stub;
			}
			return null;
		}

		/** What an abstract class leaves out of its interfaces has to be declared in C#. */
		private List<IMethodBinding> stubs(ITypeBinding type) {
			if (type.isInterface() || !Modifier.isAbstract(type.getModifiers()) && !type.isEnum() || !isOurs(type)) return List.of();
			List<IMethodBinding> all = new ArrayList<>();
			for (ITypeBinding base : newInterfaces(type))
				for (IMethodBinding method : base.getDeclaredMethods()) {
					if (!Modifier.isAbstract(method.getModifiers()) || isOfObject(method) || implementation(type, method) != null) continue;
					if (allInterfaces(type).stream().flatMap(i -> Arrays.stream(i.getDeclaredMethods())).anyMatch(m -> Modifier.isDefault(m.getModifiers()) && overrides(m, method))) continue;
					boolean before = false;
					for (ITypeBinding above = type.getSuperclass(); above != null && !before; above = above.getSuperclass()) before = stubs(above).stream().anyMatch(m -> overrides(m, method) || overrides(method, m));
					if (!before && all.stream().noneMatch(m -> overrides(m, method) || overrides(method, m))) all.add(method);
				}
			return all;
		}

		private List<ITypeBinding> newInterfaces(ITypeBinding type) {
			List<ITypeBinding> before = type.getSuperclass() == null ? List.of() : allInterfaces(type.getSuperclass());
			return allInterfaces(type).stream().filter(i -> !before.contains(i)).toList();
		}

		private IMethodBinding implementation(ITypeBinding type, IMethodBinding method) {
			for (ITypeBinding at = type; at != null; at = at.getSuperclass())
				for (IMethodBinding other : at.getDeclaredMethods()) if (!other.isConstructor() && overrides(other, method) && !Modifier.isStatic(other.getModifiers())) return other;
			return null;
		}

		/** Whether a protected method is one of another assembly, as the support library is: "protected internal" is wrong there. */
		private boolean isOfOther(IMethodBinding method) {
			for (ITypeBinding type = method.getDeclaringClass().getSuperclass(); type != null; type = type.getSuperclass())
				if (!(isOurs(type) && isWritten(type.getPackage().getName())) && Arrays.stream(type.getDeclaredMethods()).anyMatch(m -> Modifier.isProtected(m.getModifiers()) && overrides(method, m))) return true;
			return false;
		}

		private boolean isOurs(ITypeBinding type) {
			return type.getTypeDeclaration().isFromSource();
		}

		private String signature(IMethodBinding method, List<String> names) {
			StringBuilder all = new StringBuilder("(");
			int wildcards = 0;
			for (int i = 0; i < method.getParameterTypes().length; i++) {
				ITypeBinding type = method.getParameterTypes()[i];
				all.append(i == 0 ? "" : ", ").append(isOpen(type) ? opened(type, wildcards) : type(type)).append(" a" + i);
				if (isOpen(type)) wildcards += free(type);
				names.add("a" + i);
			}
			return all.append(")").toString();
		}

		private void bridges(ITypeBinding type) {
			if (type.isInterface()) {
				for (IMethodBinding own : type.getDeclaredMethods()) {
					if (Modifier.isStatic(own.getModifiers()) || Modifier.isPrivate(own.getModifiers()) || isOfObject(own)) continue;
					for (ITypeBinding base : allInterfaces(type))
						for (IMethodBinding other : base.getDeclaredMethods())
							if (overrides(own, other) && (Modifier.isDefault(own.getModifiers()) || !type(own.getReturnType()).equals(type(other.getReturnType())))) bridge(other, base);
				}
				return;
			}
			for (IMethodBinding stub : stubs(type)) {
				if (properties.setter(stub) != null) continue;
				List<String> names = new ArrayList<>();
				Properties.Property property = properties.getter(stub);
				if (property != null) {
					scope.members.add("public abstract " + type(stub.getReturnType()) + " " + property.name() + (property.settable() ? " { get; set; }\n" : " { get; }\n"));
					continue;
				}
				scope.members.add("public abstract " + type(stub.getReturnType()) + " " + methodName(stub) + methodParameters(stub, false) + signature(stub, names) + methodParameters(stub, true) + ";\n");
			}
			for (ITypeBinding base : newInterfaces(type))
				for (IMethodBinding method : base.getDeclaredMethods()) {
					if (Modifier.isStatic(method.getModifiers()) || Modifier.isPrivate(method.getModifiers()) || isOfObject(method)) continue;
					IMethodBinding own = implementation(type, method);
					if (own != null && !type(own.getReturnType()).equals(type(method.getReturnType()))) bridge(method, base);
				}
		}

		private void bridge(IMethodBinding method, ITypeBinding base) {
			if (method.getName().equals("close") && !isOurs(base) && !qualified(base).equals("java.lang.AutoCloseable")) return;
			if (properties.setter(method) != null) return;
			List<String> names = new ArrayList<>();
			String signature = signature(method, names);
			Properties.Property property = properties.getter(method);
			if (property != null) {
				String name = property.name(), of = type(method.getReturnType()) + " " + type(base) + "." + name;
				String bridge = of + (property.settable() ? " {\n\tget => " + name + ";\n\tset => " + name + " = value;\n}\n" : " => " + name + ";\n");
				if (!scope.members.contains(bridge)) scope.members.add(bridge);
				return;
			}
			String text = type(method.getReturnType()) + " " + type(base) + "." + methodName(method) + methodParameters(method, false) + signature + " {\n\t" + (type(method.getReturnType()).equals("void") ? "" : "return ") + methodName(method) + "("
					+ String.join(", ", names) + ");\n}\n";
			if (!scope.members.contains(text)) scope.members.add(text);
		}

		private void method(MethodDeclaration node, String comment) {
			IMethodBinding binding = node.resolveBinding();
			ITypeBinding type = binding.getDeclaringClass();
			if (isObjectMethod(binding, "finalize", 0)) return;
			int modifiers = node.getModifiers();
			boolean isStatic = Modifier.isStatic(modifiers);
			if (type.isInterface() && !isStatic) {
				if (isOfObject(binding)) return;
				if (Modifier.isAbstract(binding.getModifiers()))
					for (ITypeBinding base : allInterfaces(type)) for (IMethodBinding other : base.getDeclaredMethods()) if (overrides(binding, other) && type(binding.getReturnType()).equals(type(other.getReturnType()))) return;
			}
			method = node;
			Properties.Property setting = properties.setter(binding);
			if (setting != null) locals.put(((SingleVariableDeclaration) node.parameters().getFirst()).resolveBinding().getKey(), "value");
			names(node);
			returns = binding.getReturnType();
			IMethodBinding over = isStatic || type.isInterface() || Modifier.isPrivate(modifiers) ? null : isOfObject(binding) ? binding : overridden(binding);
			String kind;
			if (type.isInterface()) kind = isStatic ? "static " : "";
			else if (isStatic) kind = "static ";
			else if (Modifier.isPrivate(modifiers)) kind = "";
			else if (Modifier.isAbstract(modifiers)) kind = over != null ? "abstract override " : "abstract ";
			else if (over != null) kind = Modifier.isFinal(modifiers) ? "sealed override " : "override ";
			else kind = Modifier.isFinal(modifiers) || type.isAnonymous() || Modifier.isFinal(type.getModifiers()) && !type.isEnum() ? "" : "virtual ";
			int level = visibility.getOrDefault(root(binding), INTERNAL);
			if (Modifier.isPrivate(modifiers)) level = type.isNested() || isGeneric(type) ? INTERNAL : PRIVATE;
			if (isOfObject(binding)) level = PUBLIC;
			String text = node.getBody() == null ? null : statements(node.getBody().statements(), node.getBody());
			if (text != null && Modifier.isSynchronized(modifiers)) text = "lock (" + (isStatic ? "typeof(" + type(type.getErasure()) + ")" : "this") + ") {\n" + indent(text) + "}\n";
			String visible = type.isInterface() ? Modifier.isPrivate(modifiers) ? "private " : isStatic ? "public " : "" : (level == PROTECTED && isOfOther(binding) ? "protected" : VISIBILITY[level]) + " ";
			if (isException(type) && isObjectMethod(binding, "getMessage", 0)) {
				scope.members.add(comment + "public override string Message {\n\tget {\n" + indent(indent(text)) + "\t}\n}\n");
				return;
			}
			if (setting != null || properties.getter(binding) != null) {
				String name = methodName(binding);
				String[] parts = scope.accessors.computeIfAbsent(name, _ -> {
					scope.members.add("\0" + name);
					return new String[4];
				});
				String accessor = setting == null ? "get" : "set";
				if (setting == null) parts[0] = comment + marks(node) + visible + kind + type(binding.getReturnType()) + " " + name;
				// Documentation belongs to the property: that of the setter only if the getter has none.
				else parts[3] = comment.lines().filter(l -> l.startsWith("///")).map(l -> l + "\n").collect(Collectors.joining());
				parts[setting == null ? 1 : 2] = (setting == null ? "" : comment.lines().filter(l -> !l.startsWith("///")).map(l -> l + "\n").collect(Collectors.joining())) + accessor + (text == null ? ";" : " {\n" + indent(text) + "}");
				method = null;
				return;
			}
			String head = comment + marks(node) + visible + kind + type(binding.getReturnType()) + " " + methodName(binding) + methodParameters(binding, false) + "(" + String.join(", ", declared(node)) + ")" + (over == null ? methodParameters(binding, true) : "");
			scope.sink().add(head + (text == null ? ";\n" : " {\n" + indent(text) + "}\n"));
			method = null;
		}

		/** Tests are marked in the same way; what other annotations say has no meaning in C#. */
		private String marks(BodyDeclaration node) {
			StringBuilder all = new StringBuilder();
			for (Object o : node.modifiers()) {
				if (!(o instanceof Annotation mark) || !qualified(mark.resolveTypeBinding()).startsWith("org.junit")) continue;
				List<String> values = new ArrayList<>();
				if (mark instanceof SingleMemberAnnotation one) values.add("Value = " + expression(one.getValue()));
				if (mark instanceof NormalAnnotation many) for (Object v : many.values()) values.add(pascal(((MemberValuePair) v).getName().getIdentifier()) + " = " + expression(((MemberValuePair) v).getValue()));
				all.append("[Sharpen.JUnit." + simple(mark.resolveTypeBinding()) + (values.isEmpty() ? "" : "(" + String.join(", ", values) + ")") + "]\n");
			}
			return all.toString();
		}

		private boolean isException(ITypeBinding type) {
			for (ITypeBinding at = type; at != null; at = at.getSuperclass()) if (qualified(at).equals("java.lang.Throwable")) return true;
			return false;
		}

		private void field(FieldDeclaration node, String comment) {
			for (Object o : node.fragments()) {
				VariableDeclarationFragment fragment = (VariableDeclarationFragment) o;
				IVariableBinding field = fragment.resolveBinding();
				ITypeBinding type = field.getType(), owner = field.getDeclaringClass();
				Expression initializer = fragment.getInitializer();
				method = null;
				names(fragment);
				int modifiers = field.getModifiers();
				int level = visibility(modifiers, owner.isInterface());
				if (level == PRIVATE && (owner.isNested() || isGeneric(owner))) level = INTERNAL;
				boolean isStatic = Modifier.isStatic(modifiers), isFinal = Modifier.isFinal(modifiers);
				Object constant = isStatic && isFinal ? field.getConstantValue() : null;
				String value = initializer == null ? null : constant instanceof String s && !(initializer instanceof StringLiteral) ? literal(s) : converted(initializer, type);
				String text = comment + marks(node) + javaName(field) + VISIBILITY[level] + " ";
				boolean later = !isStatic && initializer != null && needsThis(initializer);
				if (constant instanceof Integer && initializer instanceof InfixExpression sum && overflows(sum)) value = "unchecked(" + value + ")";
				if (constant != null) text += "const ";
				else if (isStatic) text += isFinal ? "static readonly " : "static ";
				else if (isFinal && !later) text += "readonly ";
				if (Modifier.isVolatile(modifiers) && !type.getName().equals("long") && !type.getName().equals("double") && !TYPES.getOrDefault(qualified(type), "").endsWith("?")) text += "volatile ";
				String called = identifier(fieldName(field));
				text += type(type) + " " + called;
				if (value != null && isStatic && constant == null && scope.inOrder) scope.forStatic.append(called + " = " + value + ";\n");
				else if (later) scope.init.append(called + " = " + value + ";\n");
				else if (value != null) text += " = " + value;
				scope.sink().add(text + ";\n");
				comment = "";
			}
		}

		private static boolean overflows(InfixExpression node) {
			if (!(node.getLeftOperand().resolveConstantExpressionValue() instanceof Integer a) || !(node.getRightOperand().resolveConstantExpressionValue() instanceof Integer b)) return false;
			long exact = node.getOperator() == InfixExpression.Operator.PLUS ? (long) a + b : node.getOperator() == InfixExpression.Operator.MINUS ? (long) a - b : node.getOperator() == InfixExpression.Operator.TIMES ? (long) a * b : 0;
			return exact != (int) exact;
		}

		private boolean needsThis(Expression expression) {
			boolean[] found = {false};
			expression.accept(new ASTVisitor() {
				@Override
				public boolean visit(ThisExpression node) {
					return !(found[0] = true);
				}

				@Override
				public boolean visit(AnonymousClassDeclaration node) {
					return !(found[0] = true);
				}

				@Override
				public boolean visit(ClassInstanceCreation node) {
					ITypeBinding type = node.resolveTypeBinding();
					if (type.isNested() && !isStaticType(type)) found[0] = true;
					return true;
				}

				@Override
				public boolean visit(SimpleName node) {
					IBinding binding = node.resolveBinding();
					if (binding instanceof IVariableBinding v && !v.isField()) for (IVariableBinding one : scope.captured) if (one.getKey().equals(v.getVariableDeclaration().getKey())) found[0] = true;
					boolean isMember = binding instanceof IVariableBinding v && v.isField() && !v.getName().equals("length") || binding instanceof IMethodBinding m && !m.isConstructor();
					boolean isAlone = node.getLocationInParent() != QualifiedName.NAME_PROPERTY && node.getLocationInParent() != FieldAccess.NAME_PROPERTY
							&& !(node.getParent() instanceof MethodInvocation call && call.getName() == node && call.getExpression() != null) && !(node.getParent() instanceof MethodReference);
					if (isMember && isAlone && !Modifier.isStatic(binding.getModifiers())) found[0] = true;
					return true;
				}
			});
			return found[0];
		}

		// ---- names of variables

		private record Declared(IVariableBinding variable, ASTNode scope) {}

		/** C# does not have two variables of one name within each other, also not one after the other. */
		private void names(ASTNode node) {
			List<Declared> all = new ArrayList<>();
			node.accept(new ASTVisitor() {
				@Override
				public boolean visit(SingleVariableDeclaration variable) {
					add(variable);
					return true;
				}

				@Override
				public boolean visit(VariableDeclarationFragment variable) {
					add(variable);
					return true;
				}

				private void add(VariableDeclaration variable) {
					IVariableBinding binding = variable.resolveBinding();
					if (binding == null || binding.isField()) return;
					ASTNode at = variable.getParent();
					if (variable.getParent() instanceof TypePattern || variable.getParent() instanceof PatternInstanceofExpression)
						while (!(at instanceof Statement) || at instanceof IfStatement || at instanceof ExpressionStatement || at instanceof ReturnStatement || at instanceof VariableDeclarationStatement || at instanceof ThrowStatement) at = at.getParent();
					while (!(at instanceof Block || at instanceof ForStatement || at instanceof EnhancedForStatement || at instanceof CatchClause || at instanceof LambdaExpression || at instanceof MethodDeclaration || at instanceof SwitchStatement
							|| at instanceof TryStatement || at instanceof WhileStatement || at instanceof DoStatement || at instanceof FieldDeclaration || at instanceof VariableDeclarationFragment || at.getParent() == null)) at = at.getParent();
					if (at instanceof Block block && block.getParent() instanceof MethodDeclaration declaration) at = declaration;
					all.add(new Declared(binding, at));
				}
			});
			for (int i = 0; i < all.size(); i++) {
				Declared one = all.get(i);
				if (locals.containsKey(one.variable.getKey())) continue;
				String name = one.variable.getName();
				Set<String> taken = new HashSet<>();
				for (Declared other : all) {
					if (other == one || !other.variable.getName().equals(name)) continue;
					String known = locals.get(other.variable.getKey());
					if (known != null && (within(one.scope, other.scope) || within(other.scope, one.scope)) && sameClass(one.scope, other.scope)) taken.add(known);
				}
				String free = identifier(name);
				for (int n = 1; taken.contains(free); n++) free = name + "_" + n;
				locals.put(one.variable.getKey(), free);
			}
		}

		private static boolean within(ASTNode node, ASTNode in) {
			for (; node != null; node = node.getParent()) if (node == in) return true;
			return false;
		}

		private static boolean sameClass(ASTNode a, ASTNode b) {
			return classOf(a) == classOf(b);
		}

		private static ASTNode classOf(ASTNode node) {
			while (node != null && !(node instanceof AnonymousClassDeclaration) && !(node instanceof AbstractTypeDeclaration)) node = node.getParent();
			return node;
		}

		private String local(IVariableBinding variable) {
			return locals.computeIfAbsent(variable.getVariableDeclaration().getKey(), _ -> identifier(variable.getName()));
		}

		private String variable(IVariableBinding variable) {
			variable = variable.getVariableDeclaration();
			for (IVariableBinding one : scope.captured) if (one.getKey().equals(variable.getKey())) return "val_" + variable.getName();
			return local(variable);
		}

		/** The local variables of around it that a class uses. */
		private List<IVariableBinding> captured(ASTNode node) {
			Map<String, IVariableBinding> used = new LinkedHashMap<>();
			Set<String> own = new HashSet<>();
			node.accept(new ASTVisitor() {
				@Override
				public boolean visit(SimpleName name) {
					if (name.resolveBinding() instanceof IVariableBinding variable && !variable.isField() && !variable.isEnumConstant()) {
						if (name.getParent() instanceof VariableDeclaration declaration && declaration.getName() == name) own.add(variable.getKey());
						else used.putIfAbsent(variable.getVariableDeclaration().getKey(), variable.getVariableDeclaration());
					}
					return true;
				}
			});
			used.keySet().removeAll(own);
			return new ArrayList<>(used.values());
		}

		// ---- the instance around

		private static boolean has(ITypeBinding type, ITypeBinding declaring, boolean isPrivate) {
			String key = declaring.getErasure().getKey();
			if (type.getErasure().getKey().equals(key)) return true;
			return !isPrivate && allBases(type).stream().anyMatch(b -> b.getErasure().getKey().equals(key));
		}

		/** What comes before a member without a target. */
		private String path(ITypeBinding declaring, boolean isPrivate) {
			String path = "";
			for (Scope at = scope; at != null; at = at.parent) {
				if (has(at.type, declaring, isPrivate)) return path;
				path += "outer_.";
			}
			return "";
		}

		private String instance(ITypeBinding type, Scope from, String prefix) {
			String path = prefix;
			for (Scope at = from; at != null; at = at.parent) {
				if (has(at.type, type, false)) return path;
				path += ".outer_";
			}
			throw new IllegalStateException("no instance of " + type.getQualifiedName());
		}

		// ---- statements

		private String block(Statement node) {
			return node instanceof Block block ? "{\n" + indent(statements(block.statements(), block)) + "}\n" : "{\n" + indent(statement(node)) + "}\n";
		}

		private String statements(List<?> statements, ASTNode around) {
			StringBuilder all = new StringBuilder();
			int from = around.getStartPosition();
			for (Object o : statements) {
				Statement statement = (Statement) o;
				all.append(comments(from, statement.getStartPosition())).append(statement(statement));
				from = statement.getStartPosition() + statement.getLength();
			}
			return all.append(comments(from, around.getStartPosition() + around.getLength())).toString();
		}

		private String statement(Statement node) {
			return switch (node) {
				case Block s -> block(s);
				case EmptyStatement _ -> ";\n";
				case ExpressionStatement s -> effect(s.getExpression()) + ";\n";
				case VariableDeclarationStatement s -> {
					StringBuilder all = new StringBuilder();
					for (Object o : s.fragments()) {
						VariableDeclarationFragment one = (VariableDeclarationFragment) o;
						all.append(declaration(one) + ";\n");
					}
					yield all.toString();
				}
				case IfStatement s -> "if (" + expression(s.getExpression()) + ") " + block(s.getThenStatement())
						+ (s.getElseStatement() == null ? "" : s.getElseStatement() instanceof IfStatement next ? "else " + statement(next) : "else " + block(s.getElseStatement()));
				case WhileStatement s -> "while (" + expression(s.getExpression()) + ") " + loop(s, s.getBody());
				case DoStatement s -> "do " + loop(s, s.getBody()).stripTrailing() + " while (" + expression(s.getExpression()) + ");\n";
				case ForStatement s -> {
					String init = ((List<?>) s.initializers()).stream().map(i -> effect((Expression) i)).collect(Collectors.joining(", "));
					String update = ((List<?>) s.updaters()).stream().map(i -> effect((Expression) i)).collect(Collectors.joining(", "));
					yield "for (" + init + "; " + (s.getExpression() == null ? "" : expression(s.getExpression())) + "; " + update + ") " + loop(s, s.getBody());
				}
				case EnhancedForStatement s -> {
					IVariableBinding variable = s.getParameter().resolveBinding();
					String name = local(variable), type = isElementOpened(variable.getType(), s.getExpression()) ? "var" : type(variable.getType()), body = loop(s, s.getBody());
					if (isAssigned(variable, s.getBody())) {
						body = "{\n\t" + type + " " + name + " = " + name + "_each;\n" + body.substring(2);
						name += "_each";
					}
					yield "foreach (" + type + " " + name + " in " + expression(s.getExpression()) + ") " + body;
				}
				case ReturnStatement s -> s.getExpression() == null ? "return;\n" : "return " + converted(s.getExpression(), returns) + ";\n";
				case ThrowStatement s -> "throw " + expression(s.getExpression()) + ";\n";
				case BreakStatement s -> s.getLabel() == null ? "break;\n" : "goto " + label(s.getLabel(), s) + "_break;\n";
				case ContinueStatement s -> s.getLabel() == null ? "continue;\n" : "goto " + label(s.getLabel(), s) + "_continue;\n";
				case LabeledStatement s -> statement(s.getBody()) + (jumps(s, true) ? label(s.getLabel(), s.getBody()) + "_break: ;\n" : "");
				case SynchronizedStatement s -> "lock (" + expression(s.getExpression()) + ") " + block(s.getBody());
				case AssertStatement s -> "System.Diagnostics.Debug.Assert(" + expression(s.getExpression()) + ");\n";
				case TryStatement s -> tried(s);
				case SwitchStatement s -> switched(s);
				case TypeDeclarationStatement s -> {
					ITypeBinding type = s.getDeclaration().resolveBinding();
					localClasses.put(type.getKey(), simple(type) + "_" + ++anonymous);
					localCaptures.put(type.getKey(), captured(s.getDeclaration()));
					ITypeBinding savedReturns = returns;
					List<String> into = new ArrayList<>();
					declare(s.getDeclaration(), "", into);
					scope.sink().addAll(into);
					returns = savedReturns;
					yield "";
				}
				default -> throw unknown(node);
			};
		}

		private String declaration(VariableDeclarationFragment node) {
			IVariableBinding variable = node.resolveBinding();
			String type = variable.getType().isAnonymous() || variable.getType().isIntersectionType() || node.getInitializer() != null && isUnknown(variable.getType()) ? "var" : type(variable.getType());
			return type + " " + local(variable) + (node.getInitializer() == null ? "" : " = " + converted(node.getInitializer(), variable.getType()));
		}

		/** A generic class of the program whose arguments were left out: the initial value knows them. */
		private static boolean isUnknown(ITypeBinding type) {
			for (ITypeBinding at = type; at != null; at = at.getDeclaringClass()) if (at.getTypeDeclaration().isFromSource() && (at.isRawType() || at != type && Arrays.stream(at.getTypeArguments()).anyMatch(a -> a.isWildcardType() || a.isCapture()))) return true;
			return false;
		}

		private boolean isAssigned(IVariableBinding variable, Statement in) {
			boolean[] found = {false};
			in.accept(new ASTVisitor() {
				@Override
				public boolean visit(Assignment node) {
					return check(node.getLeftHandSide());
				}

				@Override
				public boolean visit(PostfixExpression node) {
					return check(node.getOperand());
				}

				@Override
				public boolean visit(PrefixExpression node) {
					return node.getOperator() != PrefixExpression.Operator.INCREMENT && node.getOperator() != PrefixExpression.Operator.DECREMENT || check(node.getOperand());
				}

				private boolean check(Expression target) {
					if (target instanceof SimpleName name && variable.isEqualTo(name.resolveBinding())) found[0] = true;
					return true;
				}
			});
			return found[0];
		}

		/** A label is unique within a method in C#. */
		private String label(SimpleName name, ASTNode from) {
			ASTNode at = from;
			while (!(at instanceof LabeledStatement l && l.getLabel().getIdentifier().equals(name.getIdentifier()))) at = at.getParent();
			ASTNode label = at;
			while (!(at instanceof MethodDeclaration || at instanceof LambdaExpression || at instanceof Initializer)) at = at.getParent();
			int[] before = {0};
			at.accept(new ASTVisitor() {
				@Override
				public boolean visit(LabeledStatement node) {
					if (node.getLabel().getIdentifier().equals(name.getIdentifier()) && node.getStartPosition() < label.getStartPosition()) before[0]++;
					return true;
				}
			});
			return name.getIdentifier() + (before[0] == 0 ? "" : "_" + before[0]);
		}

		private String loop(Statement loop, Statement body) {
			String text = block(body);
			if (loop.getParent() instanceof LabeledStatement label && jumps(label, false)) text = text.substring(0, text.length() - 2) + "\t" + label(label.getLabel(), loop) + "_continue: ;\n}\n";
			return text;
		}

		private boolean jumps(LabeledStatement label, boolean breaks) {
			boolean[] found = {false};
			label.getBody().accept(new ASTVisitor() {
				@Override
				public boolean visit(BreakStatement node) {
					if (breaks && node.getLabel() != null && node.getLabel().getIdentifier().equals(label.getLabel().getIdentifier())) found[0] = true;
					return false;
				}

				@Override
				public boolean visit(ContinueStatement node) {
					if (!breaks && node.getLabel() != null && node.getLabel().getIdentifier().equals(label.getLabel().getIdentifier())) found[0] = true;
					return false;
				}
			});
			return found[0];
		}

		private String tried(TryStatement node) {
			StringBuilder all = new StringBuilder();
			for (Object o : node.resources()) {
				String resource = o instanceof VariableDeclarationExpression d ? declaration((VariableDeclarationFragment) d.fragments().getFirst()) : expression((Expression) o);
				all.append("using (" + resource + ")\n");
			}
			String body = all + block(node.getBody());
			if (node.catchClauses().isEmpty() && node.getFinally() == null) return body;
			StringBuilder text = new StringBuilder("try " + (all.isEmpty() ? body : "{\n" + indent(body) + "}\n"));
			for (Object o : node.catchClauses()) {
				CatchClause clause = (CatchClause) o;
				IVariableBinding variable = clause.getException().resolveBinding();
				String name = local(variable), type = type(variable.getType());
				String filter = switch (qualified(variable.getType())) {
					case "java.lang.RuntimeException" -> " when (Sharpen.Throwables.IsRuntime(" + name + "))";
					case "java.lang.Error" -> " when (Sharpen.Throwables.IsError(" + name + "))";
					case "java.lang.Exception" -> " when (!Sharpen.Throwables.IsError(" + name + "))";
					default -> "";
				};
				text.append("catch (" + type + " " + name + ")" + filter + " " + block(clause.getBody()));
			}
			if (node.getFinally() != null) text.append("finally " + block(node.getFinally()));
			return text.toString();
		}

		/** Whether what follows can be reached. */
		private static boolean completes(Statement node) {
			return switch (node) {
				case ReturnStatement _, ThrowStatement _, BreakStatement _, ContinueStatement _ -> false;
				case Block s -> s.statements().isEmpty() || completes((Statement) s.statements().getLast());
				case IfStatement s -> s.getElseStatement() == null || completes(s.getThenStatement()) || completes(s.getElseStatement());
				case SynchronizedStatement s -> completes(s.getBody());
				case TryStatement s -> (s.getFinally() == null || completes(s.getFinally())) && (completes(s.getBody()) || ((List<?>) s.catchClauses()).stream().anyMatch(c -> completes(((CatchClause) c).getBody())));
				default -> true;
			};
		}

		private String label(Object value, ITypeBinding type) {
			Expression expression = (Expression) value;
			if (type.isEnum()) {
				if (expression instanceof NullLiteral) return "case null";
				IVariableBinding constant = (IVariableBinding) ((Name) expression).resolveBinding();
				return "case " + ordinal(constant) + " /* " + constant.getName() + " */";
			}
			return "case " + converted(expression, type);
		}

		private int ordinal(IVariableBinding constant) {
			Integer known = ordinals.get(constant.getKey());
			if (known != null) return known;
			try {
				Object[] all = Class.forName(constant.getDeclaringClass().getBinaryName()).getEnumConstants();
				for (int i = 0; i < all.length; i++) if (((Enum<?>) all[i]).name().equals(constant.getName())) return i;
			} catch (ClassNotFoundException e) {
				throw new IllegalStateException(e);
			}
			throw new IllegalStateException(constant.toString());
		}

		private String switched(SwitchStatement node) {
			ITypeBinding type = node.getExpression().resolveTypeBinding();
			boolean takesNull = node.statements().stream().anyMatch(s -> s instanceof SwitchCase c && c.expressions().stream().anyMatch(e -> e instanceof NullLiteral));
			StringBuilder all = new StringBuilder("switch (" + (type.isEnum() ? atom(node.getExpression()) + (takesNull ? "?" : "") + ".Ordinal()" : expression(node.getExpression())) + ") {\n");
			List<?> statements = node.statements();
			StringBuilder section = new StringBuilder();
			int from = node.getStartPosition();
			for (int i = 0; i < statements.size(); i++) {
				Statement statement = (Statement) statements.get(i);
				String comment = comments(from, statement.getStartPosition());
				from = statement.getStartPosition() + statement.getLength();
				Statement next = i + 1 < statements.size() ? (Statement) statements.get(i + 1) : null;
				if (statement instanceof SwitchCase label) {
					all.append(comment);
					if (label.isDefault()) all.append("default:\n");
					else for (Object value : label.expressions()) all.append(label(value, type) + ":\n");
					if (next == null) all.append("\tbreak;\n");
					continue;
				}
				section.append(comment).append(statement(statement));
				if (next != null && !(next instanceof SwitchCase)) continue;
				if (completes(statement)) section.append(next == null ? "break;\n" : ((SwitchCase) next).isDefault() ? "goto default;\n" : "goto " + label(((SwitchCase) next).expressions().getFirst(), type) + ";\n");
				all.append(indent(section.toString()));
				section.setLength(0);
			}
			return all.append(indent(comments(from, node.getStartPosition() + node.getLength()))).append("}\n").toString();
		}

		// ---- expressions

		private static boolean isByte(Expression node) {
			ITypeBinding type = node.resolveTypeBinding();
			return type.getName().equals("byte") || type.getName().equals("Byte") && node.resolveUnboxing();
		}

		private static boolean isPrimitive(ITypeBinding type, String... names) {
			return type.isPrimitive() && List.of(names).contains(type.getName());
		}

		/** As a target of a member or an operand of a cast. */
		private String atom(Expression node) {
			String text = expression(node);
			return node instanceof Name || node instanceof ParenthesizedExpression || node instanceof MethodInvocation || node instanceof FieldAccess || node instanceof ArrayAccess || node instanceof ThisExpression || node instanceof StringLiteral
					|| node instanceof SuperMethodInvocation || node instanceof SuperFieldAccess ? text : "(" + text + ")";
		}

		private String expression(Expression node) {
			String text = plain(node);
			if (!node.resolveUnboxing() || node instanceof ParenthesizedExpression || !isBoxed(node.resolveTypeBinding())) return text;
			return node instanceof Name || node instanceof MethodInvocation || node instanceof FieldAccess ? text + ".Value" : "(" + text + ").Value";
		}

		private static boolean isBoxed(ITypeBinding type) {
			return TYPES.getOrDefault(qualified(type), "").endsWith("?");
		}

		private static final Set<String> SEQUENCES = Set.of("java.util.List", "java.util.Set", "java.util.Collection");

		/** A list of a subclass is not a list of the class in C#. */
		private boolean isCopied(Expression node, ITypeBinding to) {
			ITypeBinding from = node.resolveTypeBinding();
			if (!SEQUENCES.contains(qualified(to)) || !to.isParameterizedType() || !from.isParameterizedType() || node instanceof ClassInstanceCreation) return false;
			if (node instanceof Name name && name.resolveBinding() instanceof IVariableBinding variable && variable.isParameter() && variable.getDeclaringMethod() != null && !variable.getDeclaringMethod().isConstructor() && isOpen(variable.getVariableDeclaration().getType())) return true;
			if (node instanceof MethodInvocation call && call.arguments().isEmpty() && call.resolveMethodBinding().getMethodDeclaration().getTypeParameters().length > 0) return false;
			return SEQUENCES.contains(qualified(from)) && !element(from).equals(element(to));
		}

		private String element(ITypeBinding type) {
			String text = arguments(type);
			return text.substring(1, text.length() - 1);
		}

		private String copied(String text, ITypeBinding to) {
			String name = qualified(to);
			return top("Sharpen", "Collections", false) + "." + (name.equals("java.util.Set") ? "SetOf" : "ListOf") + "<" + element(to) + ">(" + text + ")";
		}

		private String body(Expression node) {
			return node instanceof LambdaExpression l ? lambda(l) : reference((MethodReference) node);
		}

		/** As a value of the type. */
		private String converted(Expression node, ITypeBinding to) {
			if (to == null) return expression(node);
			if (node instanceof ParenthesizedExpression in) return "(" + converted(in.getExpression(), to) + ")";
			ITypeBinding from = node.resolveTypeBinding();
			if ((node instanceof LambdaExpression || node instanceof MethodReference) && to.isParameterizedType() && !to.isRawType()) return "new " + type(to, "Lambda") + "(" + body(node) + ")";
			Expression made = node instanceof CastExpression c ? c.getExpression() : node;
			if (made instanceof ArrayCreation creation && to.isArray() && creation.getInitializer() == null && from.getDimensions() == to.getDimensions() && isGeneric(from.getElementType()) && !type(from).equals(type(to))) return array(creation, to);
			if (isCopied(node, to)) return copied(expression(node), to);
			if (from.isNullType()) return to.isTypeVariable() || to.isCapture() || to.isWildcardType() ? "default" : "null";
			if (node instanceof ConditionalExpression c && !from.isPrimitive()) return expression(c.getExpression()) + " ? " + converted(c.getThenExpression(), to) + " : " + converted(c.getElseExpression(), to);
			String text = expression(node);
			String target = isBoxed(to) ? TYPES.get(qualified(to)).replace("?", "") : to.getName();
			String own = from.isPrimitive() ? from.getName() : isBoxed(from) && node.resolveUnboxing() ? TYPES.get(qualified(from)).replace("?", "") : null;
			if (own != null && (to.isPrimitive() || isBoxed(to)) && !own.equals(target)) {
				Object constant = node.resolveConstantExpressionValue();
				if (own.equals("byte")) return target.equals("char") ? "unchecked((char)(sbyte)" + atom(node) + ")" : "(sbyte)" + atom(node);
				if (target.equals("byte") || target.equals("char") || target.equals("short")) {
					if (constant instanceof Integer value && value >= 0 && !target.equals("char") && node instanceof NumberLiteral) return text;
					return "unchecked((" + target + ")(" + text + "))";
				}
			}
			if (qualified(to).equals("java.lang.CharSequence") && qualified(from).equals("java.lang.String")) return top("Sharpen", "Strings", false) + ".Chars(" + text + ")";
			return text;
		}

		/** An operand of an operator that calculates with int: a byte is signed there. */
		private String operand(Expression node, Expression other, InfixExpression.Operator operator) {
			if (!isByte(node)) return expression(node);
			Object constant = other == null ? null : other.resolveConstantExpressionValue();
			long value = constant instanceof Character c ? c : constant instanceof Number n ? n.longValue() : -1;
			if (operator == InfixExpression.Operator.AND && value >= 0 && value <= 255) return expression(node);
			if (operator == InfixExpression.Operator.EQUALS || operator == InfixExpression.Operator.NOT_EQUALS) if (other != null && isByte(other) || value >= 0 && value <= 127) return expression(node);
			return node.resolveConstantExpressionValue() instanceof Byte b && b < 0 ? "unchecked((sbyte)" + atom(node) + ")" : "(sbyte)" + atom(node);
		}

		/** An expression whose value is not used. */
		private String effect(Expression node) {
			if (node instanceof ParenthesizedExpression in) return effect(in.getExpression());
			// A property alone is no statement of C#.
			IMethodBinding called = node instanceof MethodInvocation m ? m.resolveMethodBinding() : node instanceof SuperMethodInvocation s ? s.resolveMethodBinding() : null;
			return (called != null && properties.getter(called) != null ? "_ = " : "") + plain(node);
		}

		private String plain(Expression node) {
			return switch (node) {
				case SimpleName n -> name(n);
				case QualifiedName n -> {
					IBinding binding = n.resolveBinding();
					if (binding instanceof ITypeBinding type) yield plain(type);
					IVariableBinding field = (IVariableBinding) binding;
					if (!(n.getQualifier().resolveBinding() instanceof ITypeBinding)) yield field(field, expression(n.getQualifier()));
					// "Type.name" is not "name" where a variable has the same name.
					String name = identifier(fieldName(field));
					yield locals.containsValue(name) ? plain(field.getDeclaringClass()) + "." + name : field(field, null);
				}
				case FieldAccess n -> field(n.resolveFieldBinding(), n.getExpression() instanceof ThisExpression t && t.getQualifier() == null ? "this" : atom(n.getExpression()));
				case SuperFieldAccess n -> field(n.resolveFieldBinding(), "base");
				case ThisExpression n -> n.getQualifier() == null ? "this" : instance(n.getQualifier().resolveTypeBinding(), scope, "this");
				case ParenthesizedExpression n -> "(" + expression(n.getExpression()) + ")";
				case NumberLiteral n -> number(n);
				case StringLiteral n -> literal(n.getLiteralValue());
				case TextBlock n -> literal(n.getLiteralValue());
				case CharacterLiteral n -> literal(n.charValue());
				case BooleanLiteral n -> String.valueOf(n.booleanValue());
				case NullLiteral _ -> "null";
				case TypeLiteral n -> "typeof(" + type(n.getType().resolveBinding()).replace("?", "") + ")";
				case VariableDeclarationExpression n -> {
					List<String> all = new ArrayList<>();
					for (Object o : n.fragments()) {
						String one = declaration((VariableDeclarationFragment) o);
						String type = type(((VariableDeclarationFragment) o).resolveBinding().getType()) + " ";
						all.add(all.isEmpty() ? one : one.substring(type.length()));
					}
					yield String.join(", ", all);
				}
				case Assignment n -> assignment(n);
				case InfixExpression n -> infix(n);
				case PrefixExpression n -> {
					if (n.getOperator() == PrefixExpression.Operator.INCREMENT || n.getOperator() == PrefixExpression.Operator.DECREMENT) yield n.getOperator() + plain(n.getOperand());
					yield n.getOperator() + (isByte(n.getOperand()) ? "(sbyte)" + atom(n.getOperand()) : expression(n.getOperand()));
				}
				case PostfixExpression n -> plain(n.getOperand()) + n.getOperator();
				case ConditionalExpression n -> conditional(n);
				case InstanceofExpression n -> {
					ITypeBinding type = n.getRightOperand().resolveBinding();
					if (qualified(type).equals("java.lang.RuntimeException")) yield "Sharpen.Throwables.IsRuntime(" + expression(n.getLeftOperand()) + ")";
					if (qualified(type).equals("java.lang.Error")) yield "Sharpen.Throwables.IsError(" + expression(n.getLeftOperand()) + ")";
					yield atom(n.getLeftOperand()) + " is " + meant(n, type, n.getLeftOperand()).replace("?", "");
				}
				case PatternInstanceofExpression n -> {
					IVariableBinding variable = ((TypePattern) n.getPattern()).getPatternVariable2().resolveBinding();
					String is = atom(n.getLeftOperand()) + " is " + meant(n, variable.getType(), n.getLeftOperand()).replace("?", "") + " " + local(variable);
					yield qualified(variable.getType()).equals("java.lang.RuntimeException") ? "(" + is + " && Sharpen.Throwables.IsRuntime(" + local(variable) + "))" : qualified(variable.getType()).equals("java.lang.Error") ? "(" + is + " && Sharpen.Throwables.IsError(" + local(variable) + "))" : is;
				}
				case CastExpression n -> cast(n);
				case ArrayAccess n -> atom(n.getArray()) + "[" + (isByte(n.getIndex()) ? "(sbyte)" : "") + expression(n.getIndex()) + "]";
				case ArrayCreation n -> array(n, n.getType().resolveBinding());
				case ArrayInitializer n -> "new " + type(n.resolveTypeBinding()) + elements(n);
				case ClassInstanceCreation n -> creation(n);
				case MethodInvocation n -> invocation(n);
				case SuperMethodInvocation n -> call(n.resolveMethodBinding(), "base", null, arguments(n.arguments(), n.resolveMethodBinding()));
				case LambdaExpression n -> "new " + type(n.resolveTypeBinding(), "Lambda") + "(" + lambda(n) + ")";
				case MethodReference n -> "new " + type(n.resolveTypeBinding(), "Lambda") + "(" + reference(n) + ")";
				default -> throw unknown(node);
			};
		}

		private String name(SimpleName node) {
			IBinding binding = node.resolveBinding();
			if (binding instanceof ITypeBinding type) return plain(type);
			IVariableBinding variable = (IVariableBinding) binding;
			if (!variable.isField()) return variable(variable);
			return field(variable, null);
		}

		private String field(IVariableBinding field, String target) {
			ITypeBinding declaring = field.getDeclaringClass();
			if (declaring == null) return target + ".Length";
			String name = identifier(fieldName(field));
			if (Modifier.isStatic(field.getModifiers())) {
				if (target == null && !declaring.isInterface() && !isGeneric(declaring) && (name.equals(field.getName()) || !locals.containsValue(name)))
					for (Scope at = scope; at != null; at = at.parent) if (at.type.getErasure().isEqualTo(declaring.getErasure())) return name;
				return plain(declaring) + "." + name;
			}
			return target != null ? target + "." + name : path(declaring, Modifier.isPrivate(field.getModifiers())) + name;
		}

		private static String number(NumberLiteral node) {
			String token = node.getToken();
			Object value = node.resolveConstantExpressionValue();
			String digits = token.toLowerCase(Locale.ROOT);
			if (digits.startsWith("0x") || digits.startsWith("0b")) {
				if (value instanceof Integer i && i < 0) return "unchecked((int)" + token + ")";
				if (value instanceof Long l && l < 0) return "unchecked((long)" + token.substring(0, token.length() - 1) + "UL)";
				return token.replace('l', 'L');
			}
			if (value instanceof Integer i && token.length() > 1 && token.startsWith("0")) return String.valueOf(i);
			return token.replace('l', 'L').replaceAll("\\.$", ".0");
		}

		private static void escape(StringBuilder into, char c) {
			switch (c) {
				case '\\' -> into.append("\\\\");
				case '"' -> into.append("\\\"");
				case '\n' -> into.append("\\n");
				case '\r' -> into.append("\\r");
				case '\t' -> into.append("\\t");
				default -> {
					if (c < ' ' || c > '~') into.append(String.format("\\u%04x", (int) c));
					else into.append(c);
				}
			}
		}

		private static String literal(String value) {
			StringBuilder all = new StringBuilder("\"");
			for (char c : value.toCharArray()) escape(all, c);
			return all.append('"').toString();
		}

		private static String literal(char value) {
			if (value == '\'') return "'\\''";
			if (value == '"') return "'\"'";
			StringBuilder all = new StringBuilder("'");
			escape(all, value);
			return all.append('\'').toString();
		}

		private String conditional(ConditionalExpression node) {
			ITypeBinding type = node.resolveTypeBinding();
			String then = converted(node.getThenExpression(), type), other = converted(node.getElseExpression(), type);
			ITypeBinding a = node.getThenExpression().resolveTypeBinding(), b = node.getElseExpression().resolveTypeBinding();
			if (!type.isPrimitive() && !type.isIntersectionType() && !type.isNullType() && !(type(a).equals(type(b)))) {
				if (!a.isNullType() || type.isTypeVariable()) then = "(" + type(type) + ")(" + then + ")";
				else other = "(" + type(type) + ")(" + other + ")";
			}
			return expression(node.getExpression()) + " ? " + then + " : " + other;
		}

		private String cast(CastExpression node) {
			ITypeBinding to = node.getType().resolveBinding();
			Expression value = node.getExpression();
			while (value instanceof ParenthesizedExpression in) value = in.getExpression();
			// An array of a type parameter is an array of its bound in Java, and really one of the type in C#.
			if (to.isArray() && value instanceof ArrayCreation creation && !type(to).equals(type(value.resolveTypeBinding()))) return array(creation, to);
			ITypeBinding from = value.resolveTypeBinding();
			if (to.isPrimitive()) {
				String target = type(to), text = isByte(value) && !target.equals("byte") ? "(sbyte)" + atom(value) : atom(value);
				if (value instanceof NumberLiteral && !target.equals("byte") && !target.equals("char") && !target.equals("short")) return "(" + target + ")" + expression(value);
				boolean isNarrow = !target.equals("float") && !target.equals("double") && !target.equals("bool");
				return isNarrow && value.resolveConstantExpressionValue() != null || target.equals("char") && isByte(value) ? "unchecked((" + target + ")" + text + ")" : "(" + target + ")" + text;
			}
			if (value instanceof LambdaExpression || value instanceof MethodReference) return expression(value);
			boolean viaObject = to.isTypeVariable() || from.isTypeVariable() || from.isCapture() || (isGeneric(to) || isGeneric(from)) && !from.isAssignmentCompatible(to);
			return "(" + meant(node, to, value) + ")" + (viaObject ? "(object)" : "") + atom(value);
		}

		/**
		 * A loop variable with a raw type or wildcards: foreach of C# casts each element to the type that is written, which fails where the
		 * elements have other arguments. The element's own type does not.
		 */
		private boolean isElementOpened(ITypeBinding declared, Expression sequence) {
			if (!declared.isRawType() && Arrays.stream(declared.getTypeArguments()).noneMatch(ITypeBinding::isWildcardType)) return false;
			ITypeBinding of = sequence.resolveTypeBinding();
			if (of.isArray()) return of.getComponentType().getErasure().getKey().equals(declared.getErasure().getKey());
			return supertypes(of).stream().anyMatch(t -> qualified(t).equals("java.lang.Iterable") && t.getTypeArguments().length == 1
					&& t.getTypeArguments()[0].getErasure().getKey().equals(declared.getErasure().getKey()));
		}

		/**
		 * The type that a test or a cast of Java means by a raw type or one with wildcards. Java does not look at the arguments, C# does: they
		 * have to be those that the object has. The type of the operand says them; else any will do for a parameter that is only given back.
		 */
		private String meant(ASTNode node, ITypeBinding to, Expression operand) {
			ITypeBinding declaration = to.getTypeDeclaration();
			if (to.isArray() || !isGeneric(to) || TYPES.containsKey(qualified(to))) return type(to);
			ITypeBinding[] parameters = declaration.getTypeParameters(), arguments = to.getTypeArguments();
			if (!to.isRawType() && Arrays.stream(arguments).noneMatch(ITypeBinding::isWildcardType)) return type(to);
			ITypeBinding from = operand.resolveTypeBinding();
			if (from.isNullType()) return type(to);
			Map<String, ITypeBinding> said = new HashMap<>();
			List<ITypeBinding> own = supertypes(from);
			for (ITypeBinding above : supertypes(declaration))
				for (ITypeBinding other : own) {
					if (!other.getErasure().getKey().equals(above.getErasure().getKey())) continue;
					ITypeBinding[] mine = above.isGenericType() ? above.getTypeParameters() : above.getTypeArguments(), theirs = other.getTypeArguments();
					for (int i = 0; i < mine.length && i < theirs.length; i++)
						if (mine[i].isTypeVariable()) said.putIfAbsent(mine[i].getKey(), theirs[i]); // A wildcard of the operand means its bound, as in its own type.
				}
			Set<Integer> back = declaration.isInterface() ? given(declaration) : Set.of();
			List<String> all = new ArrayList<>();
			for (int i = 0; i < parameters.length; i++) {
				ITypeBinding argument = to.isRawType() ? null : arguments[i];
				ITypeBinding known = argument != null && !argument.isWildcardType() ? argument : said.get(parameters[i].getKey());
				if (known == null) {
					if (!back.contains(i) && !(i == 0 && COVARIANT.contains(qualified(to))))
						throw new IllegalStateException(ast.getLineNumber(node.getStartPosition()) + ": C# cannot test or cast to " + to.getName()
								+ " without knowing its arguments; say them or ask something else in the patch: " + node);
					known = argument != null && argument.getBound() != null ? argument.getBound() : parameters[i].getErasure();
				}
				all.add(type(known));
			}
			return named(to, "") + "<" + String.join(", ", all) + ">";
		}

		private static List<ITypeBinding> supertypes(ITypeBinding type) {
			List<ITypeBinding> all = new ArrayList<>(List.of(type));
			for (int i = 0; i < all.size(); i++) {
				ITypeBinding at = all.get(i);
				if (at.isTypeVariable() || at.isCapture() || at.isWildcardType()) all.addAll(List.of(at.getTypeBounds()));
				if (at.getSuperclass() != null) all.add(at.getSuperclass());
				all.addAll(List.of(at.getInterfaces()));
			}
			return all;
		}

		private String array(ArrayCreation node, ITypeBinding type) {
			if (node.getInitializer() != null) return "new " + type(type) + elements(node.getInitializer());
			List<String> sizes = ((List<?>) node.dimensions()).stream().map(d -> expression((Expression) d)).toList();
			String element = type(type.getElementType());
			if (sizes.size() == 1) return "new " + element + "[" + sizes.getFirst() + "]" + "[]".repeat(type.getDimensions() - 1);
			return top("Sharpen", "Arrays", false) + ".New<" + element + "[]".repeat(type.getDimensions() - sizes.size()) + ">(" + String.join(", ", sizes) + ")";
		}

		private String elements(ArrayInitializer node) {
			ITypeBinding element = node.resolveTypeBinding().getComponentType();
			return " { " + ((List<?>) node.expressions()).stream().map(e -> converted((Expression) e, element)).collect(Collectors.joining(", ")) + " }";
		}

		private String assignment(Assignment node) {
			Expression left = node.getLeftHandSide(), right = node.getRightHandSide();
			ITypeBinding type = left.resolveTypeBinding(), from = right.resolveTypeBinding();
			String target = plain(left), operator = node.getOperator().toString();
			if (operator.equals("=")) return target + " = " + converted(right, type);
			if (qualified(type).equals("java.lang.String")) return target + " += " + printed(right);
			if (isPrimitive(type, "boolean")) return target + " " + operator + " " + expression(right);
			String value = isByte(right) && !type.getName().equals("byte") ? "(sbyte)" + atom(right) : expression(right);
			String own = type(type).replace("?", ""), short1 = operator.substring(0, operator.length() - 1);
			boolean isShift = operator.contains("<<") || operator.contains(">>");
			String fromName = from.isPrimitive() ? from.getName() : TYPES.getOrDefault(qualified(from), "").replace("?", "");
			if (isShift) {
				if (own.equals("byte")) return target + " = unchecked((byte)((sbyte)" + target + " " + short1 + " " + value + "))";
				return target + " " + operator + " " + (fromName.equals("long") ? "(int)(" + value + ")" : value);
			}
			boolean isNarrow = List.of("byte", "short", "char").contains(own) && !fromName.equals(own) || own.equals("int") && List.of("long", "float", "double").contains(fromName) || own.equals("long") && List.of("float", "double").contains(fromName)
					|| own.equals("float") && fromName.equals("double");
			if (!isNarrow) return target + " " + operator + " " + value;
			return target + " = unchecked((" + own + ")(" + (own.equals("byte") && !"|=&=^=".contains(operator) ? "(sbyte)" : "") + target + " " + short1 + " (" + value + ")))";
		}

		/** What Java writes for a value that is added to a string. */
		private String printed(Expression node) {
			ITypeBinding type = node.resolveTypeBinding();
			String of = top("Sharpen", "Strings", false) + ".Of(";
			if (type.isNullType()) return "\"null\"";
			if (isPrimitive(type, "boolean", "float", "double") || isBoxed(type) || isException(type) || type.isArray()) return of + plain(node) + ")";
			if (isPrimitive(type, "byte")) return "(sbyte)" + atom(node);
			if (node instanceof ParenthesizedExpression in && in.getExpression() instanceof ConditionalExpression && !type.isPrimitive()) return printed(in.getExpression());
			if (node instanceof ConditionalExpression c && !type.isPrimitive()) return "(" + expression(c.getExpression()) + " ? " + printed(c.getThenExpression()) + " : " + printed(c.getElseExpression()) + ")";
			return node instanceof ConditionalExpression || node instanceof Assignment || node instanceof CastExpression ? "(" + expression(node) + ")" : expression(node);
		}

		private String infix(InfixExpression node) {
			InfixExpression.Operator operator = node.getOperator();
			List<Expression> all = new ArrayList<>(List.of(node.getLeftOperand(), node.getRightOperand()));
			for (Object o : node.extendedOperands()) all.add((Expression) o);
			Expression left = all.get(0), right = all.get(1);
			if (operator == InfixExpression.Operator.PLUS && qualified(node.resolveTypeBinding()).equals("java.lang.String")) {
				boolean isText = isString(left) || isString(right);
				StringBuilder text = new StringBuilder(isText ? printed(left) : operand(left, right, operator));
				for (int i = 1; i < all.size(); i++) {
					isText |= isString(all.get(i));
					text.append(" + ").append(isText ? printed(all.get(i)) : operand(all.get(i), all.get(i - 1), operator));
				}
				return text.toString();
			}
			if (operator == InfixExpression.Operator.EQUALS || operator == InfixExpression.Operator.NOT_EQUALS) {
				ITypeBinding a = left.resolveTypeBinding(), b = right.resolveTypeBinding();
				// The operator of C# compares the content of strings.
				if (isString(left) && isString(right)) return (operator == InfixExpression.Operator.EQUALS ? "" : "!") + "ReferenceEquals(" + expression(left) + ", " + expression(right) + ")";
				boolean isObject = !a.isPrimitive() && !b.isPrimitive() && !a.isNullType() && !b.isNullType() && !(isBoxed(a) && isBoxed(b));
				if (isObject && (a.isTypeVariable() || b.isTypeVariable() || !type(a).equals(type(b)))) return "(object)" + atom(left) + " " + operator + " (object)" + atom(right);
			}
			boolean isShift = operator == InfixExpression.Operator.LEFT_SHIFT || operator == InfixExpression.Operator.RIGHT_SHIFT_SIGNED || operator == InfixExpression.Operator.RIGHT_SHIFT_UNSIGNED;
			StringBuilder text = new StringBuilder(operand(left, right, operator));
			for (int i = 1; i < all.size(); i++) {
				Expression one = all.get(i);
				String value = operand(one, all.get(i - 1), operator);
				if (isShift && (isPrimitive(one.resolveTypeBinding(), "long"))) value = "(int)(" + value + ")";
				text.append(" " + operator + " ").append(value);
			}
			return text.toString();
		}

		private static boolean isString(Expression node) {
			return qualified(node.resolveTypeBinding()).equals("java.lang.String");
		}

		// ---- calls

		private List<String> arguments(List<?> arguments, IMethodBinding method) {
			ITypeBinding[] types = method.getParameterTypes(), declared = method.getMethodDeclaration().getParameterTypes();
			List<String> all = new ArrayList<>();
			for (int i = 0; i < arguments.size(); i++) {
				Expression argument = (Expression) arguments.get(i);
				ITypeBinding from = argument.resolveTypeBinding(), to = types[Math.min(i, types.length - 1)];
				if (!method.isConstructor() && isOpen(declared[Math.min(i, types.length - 1)])) {
					all.add(from.isNullType() ? "(" + type(to) + ")null" : expression(argument));
					continue;
				}
				if (from.isNullType() && qualified(method.getDeclaringClass()).equals("java.util.Arrays") && method.getName().equals("fill")) {
					all.add("default");
					continue;
				}
				if (method.isVarargs() && i >= types.length - 1) {
					if (from.isNullType() && arguments.size() == types.length) {
						all.add("(" + type(to) + ")null");
						continue;
					}
					if (arguments.size() != types.length || !from.isArray() || from.getDimensions() < to.getDimensions()) to = to.getComponentType();
				}
				all.add(qualified(method.getDeclaringClass()).equals("java.lang.String") && isString(argument) ? expression(argument) : converted(argument, to));
			}
			return all;
		}

		/** Arguments of a constructor, for the exceptions of .NET, too. */
		private List<String> created(IMethodBinding constructor, List<?> arguments) {
			List<String> all = arguments(arguments, constructor);
			String type = qualified(constructor.getDeclaringClass());
			if (!"Throwables".equals(HELPERS.get(type)) || arguments.isEmpty()) return all;
			ITypeBinding first = constructor.getParameterTypes()[0];
			String helper = top("Sharpen", "Throwables", false);
			if (all.size() == 1 && isException(first)) return List.of(helper + ".TextOf(" + all.getFirst() + ")", all.getFirst());
			if (all.size() == 1 && !qualified(first).equals("java.lang.String")) return List.of(helper + ".TextOf(" + all.getFirst() + ")");
			return all.size() > 2 ? all.subList(0, 2) : all;
		}

		private String creation(ClassInstanceCreation node) {
			ITypeBinding type = node.resolveTypeBinding();
			if (node.getAnonymousClassDeclaration() != null) return anonymous(node.getAnonymousClassDeclaration(), node.resolveConstructorBinding(), node.arguments(), node.getExpression() == null ? null : expression(node.getExpression()));
			List<String> all = created(node.resolveConstructorBinding(), node.arguments());
			if (qualified(type).equals("java.lang.String")) return top("Sharpen", "Strings", false) + ".New(" + String.join(", ", all) + ")";
			if (isBoxed(type)) return "(" + type(type) + ")(" + all.getFirst() + ")";
			List<String> hidden = new ArrayList<>();
			ITypeBinding declaration = type.getTypeDeclaration();
			if (type.isLocal()) {
				boolean inside = false;
				for (Scope at = scope; at != null; at = at.parent) inside |= at.type.isEqualTo(declaration);
				if (inside) throw unknown(node);
				if (!scope.isStatic) hidden.add("this");
				for (IVariableBinding variable : localCaptures.get(declaration.getKey())) hidden.add(variable(variable));
			} else if (type.isNested() && !isStaticType(type)) hidden.add(node.getExpression() != null ? expression(node.getExpression()) : instance(type.getDeclaringClass(), scope, "this"));
			hidden.addAll(all);
			return "new " + base(type) + "(" + String.join(", ", hidden) + ")";
		}

		private String anonymous(AnonymousClassDeclaration node, IMethodBinding constructor, List<?> arguments, String outer) {
			ITypeBinding type = node.resolveBinding();
			ITypeBinding base = type.getInterfaces().length > 0 ? type.getInterfaces()[0] : type.getSuperclass();
			String name = simple(base) + "_" + ++anonymous;
			localClasses.put(type.getKey(), name);
			List<String> values = new ArrayList<>(), extra = new ArrayList<>(), forBase = new ArrayList<>();
			boolean hasOuter = !scope.isStatic;
			if (hasOuter) values.add("this");
			List<IVariableBinding> captured = captured(node);
			for (IVariableBinding variable : captured) values.add(variable(variable));
			// The enclosing instance and the arguments are known here, not in the class.
			if (base.isNested() && !isStaticType(base) && !base.isLocal()) {
				values.add(outer != null ? outer : instance(base.getDeclaringClass(), scope, "this"));
				extra.add(type(base.getDeclaringClass()) + " base_");
				forBase.add("base_");
			}
			List<String> given = arguments(arguments, constructor);
			for (int i = 0; i < given.size(); i++) {
				ITypeBinding[] types = constructor.getParameterTypes();
				ITypeBinding one = types[Math.min(i, types.length - 1)];
				if (constructor.isVarargs() && i >= types.length - 1 && !((Expression) arguments.get(i)).resolveTypeBinding().isArray()) one = one.getComponentType();
				values.add(given.get(i));
				extra.add(type(one) + " base" + i + "_");
				forBase.add("base" + i + "_");
			}
			ITypeBinding[] generic = method == null ? new ITypeBinding[0] : method.resolveBinding().getTypeParameters();
			ITypeBinding savedReturns = returns;
			MethodDeclaration savedMethod = method;
			Scope own = new Scope(type, scope, node);
			own.hasOuter = hasOuter;
			own.captured.addAll(captured);
			scope = own;
			String body = body(name, type, new ArrayList<>(node.bodyDeclarations()), node.getStartPosition(), node.getStartPosition() + node.getLength());
			List<String> parameters = hiddenParameters();
			parameters.addAll(extra);
			String create = "internal " + name + "(" + String.join(", ", parameters) + ")" + (forBase.isEmpty() ? "" : " : base(" + String.join(", ", forBase) + ")") + " {\n" + indent(start()) + "}\n\n";
			String[] head = beforeBase(type, name, bases(type), indent(create) + body);
			String text = "private sealed class " + name + parameters(generic) + head[0] + head[1] + constraints(generic) + " {\n" + head[2] + "}\n";
			List<String> shared = own.shared;
			scope = own.parent;
			returns = savedReturns;
			method = savedMethod;
			scope.sink().add(text.replaceFirst("private sealed", "internal sealed"));
			scope.sink().addAll(shared);
			return "new " + name + parameters(generic) + "(" + String.join(", ", values) + ")";
		}

		private String invocation(MethodInvocation node) {
			IMethodBinding method = node.resolveMethodBinding();
			List<String> arguments = arguments(node.arguments(), method);
			Expression target = node.getExpression();
			if (target == null) return call(method, null, null, arguments);
			if (Modifier.isStatic(method.getModifiers())) return call(method, "", null, arguments);
			if (target instanceof ThisExpression t && t.getQualifier() == null) return call(method, "this", scope.type, arguments);
			if (method.getName().equals("stream") && target instanceof Name && target.resolveTypeBinding().isParameterizedType() && isCopied(target, target.resolveTypeBinding())) return copied(expression(target), target.resolveTypeBinding()) + ".Stream()";
			return call(method, atom(target), target.resolveTypeBinding(), arguments);
		}

		/** @param target null without one, "base" for super */
		private String call(IMethodBinding method, String target, ITypeBinding type, List<String> arguments) {
			ITypeBinding declaring = method.getDeclaringClass();
			String of = qualified(declaring), name = methodName(method), list = "(" + String.join(", ", arguments) + ")";
			// What follows the receiver.
			String member = properties.getter(method) != null ? name : properties.setter(method) != null ? name + " = " + arguments.getFirst() : name + generic(method) + list;
			if (Modifier.isStatic(method.getModifiers())) {
				boolean isOwn = !declaring.isInterface() && !isGeneric(declaring) && scope.type.getErasure().isEqualTo(declaring.getErasure());
				return (isOwn ? "" : plain(declaring) + ".") + name + generic(method) + list;
			}
			if (declaring.isArray() || type != null && type.isArray()) {
				if (method.getName().equals("clone")) return "((" + type(type) + ")" + target + ".Clone())";
				if (method.getName().equals("getClass")) return target + ".GetType()";
			}
			if (of.equals("java.lang.String")) {
				switch (method.getName()) {
					case "length": return target + ".Length";
					case "charAt": return target + "[" + arguments.getFirst() + "]";
					case "equals": return target + ".Equals" + list;
					case "toString": return target;
					default: break;
				}
			}
			String receiver = target == null ? path(declaring, Modifier.isPrivate(method.getModifiers())) : target;
			String object = target == null ? receiver.isEmpty() ? "this" : receiver.substring(0, receiver.length() - 1) : target.equals("base") ? "this" : target;
			if (of.equals("java.lang.Enum") && method.getName().equals("name") && properties.has(type != null ? type : scope.type, "Name")) return "((Sharpen.Enum)" + object + ").Name()";
			boolean isThrowable = "Throwables".equals(HELPERS.get(of)) || isException(declaring) && isOfObject(method);
			if (isThrowable && (method.getName().equals("getMessage") || method.getName().equals("getLocalizedMessage"))) return (target == null ? receiver : target + ".") + "Message";
			if (isException(declaring) && isObjectMethod(method, "getMessage", 0)) return (target == null ? receiver : target + ".") + "Message";
			if (of.equals("java.lang.Object") || isOfObject(method)) {
				switch (method.getName()) {
					case "getClass": {
						ITypeBinding seen = type != null ? type : scope.type;
						boolean hidden = Stream.concat(Stream.of(seen), allBases(seen).stream()).flatMap(t -> Arrays.stream(t.getDeclaredMethods())).anyMatch(m -> m.getName().equals("getType") && m.getParameterTypes().length == 0);
						return (hidden ? "((object)" + object + ")" : object) + ".GetType()";
					}
					case "wait", "notify", "notifyAll": return "Sharpen.Monitors." + name + "(" + String.join(", ", concat(object, arguments)) + ")";
					case "clone": return (target == null || target.equals("base") ? "" : target + ".") + "MemberwiseClone()";
					case "toString":
						if (type != null && (isException(type) || isBoxed(type))) return top("Sharpen", "Strings", false) + ".Of(" + object + ")";
						break;
					default: break;
				}
				if (!isThrowable) return (target == null ? receiver : target + ".") + name + list;
			}
			if (of.equals("java.lang.reflect.Constructor") && method.getName().equals("newInstance")) return "((" + type(method.getReturnType()) + ")" + target + ".NewInstance" + list + ")";
			String helper = HELPERS.get(of);
			// A method that .NET has, too, but with another meaning, has another name; the others are extension methods.
			if (helper != null && !helper.equals("Number") && !HIDDEN.contains(of + "." + method.getName())) {
				String known = RENAMED.getOrDefault(of + "." + method.getName() + arguments.size(), RENAMED.get(of + "." + method.getName()));
				String called = known != null ? known : name.equals("ToString") ? "ToText" : name.equals("GetHashCode") ? "HashCode" : name;
				String text = object + "." + called + list;
				return of.equals("java.lang.Class") && (called.equals("Cast")) ? "((" + type(method.getReturnType()) + ")" + text + ")" : text;
			}
			if (helper != null) return top("Sharpen", helper, false) + "." + (name.equals("ToString") ? "ToText" : name.equals("GetHashCode") ? "HashCode" : name) + "(" + String.join(", ", concat(object, arguments)) + ")";
			// C# finds a default method only through the interface.
			ITypeBinding seen = target == null ? receiver.isEmpty() ? scope.type : null : type;
			if (Modifier.isDefault(method.getModifiers()) && seen != null && !seen.isInterface() && !seen.isTypeVariable() && !target(target)) return "((" + type(declaring) + ")" + object + ")." + member;
			return (target == null ? receiver : target + ".") + member;
		}

		private static boolean target(String target) {
			return "base".equals(target);
		}

		private static List<String> concat(String first, List<String> rest) {
			List<String> all = new ArrayList<>(List.of(first));
			all.addAll(rest);
			return all;
		}

		private String generic(IMethodBinding method) {
			ITypeBinding[] arguments = method.getTypeArguments();
			if (arguments.length == 0 || method.isRawMethod() || hasOpen(method)) return "";
			return "<" + Arrays.stream(arguments).map(this::type).collect(Collectors.joining(", ")) + ">";
		}

		private String lambda(LambdaExpression node) {
			ITypeBinding type = node.resolveTypeBinding();
			IMethodBinding function = type.getFunctionalInterfaceMethod();
			if (method == null) names(node);
			String names = ((List<?>) node.parameters()).stream().map(p -> local(((VariableDeclaration) p).resolveBinding())).collect(Collectors.joining(", "));
			ITypeBinding saved = returns;
			returns = function.getReturnType();
			String body = node.getBody() instanceof Block block ? "{\n" + indent(statements(block.statements(), block)) + "}" : type(returns).equals("void") ? effect((Expression) node.getBody()) : converted((Expression) node.getBody(), returns);
			returns = saved;
			return "(" + names + ") => " + body;
		}

		private String reference(MethodReference node) {
			ITypeBinding type = node.resolveTypeBinding();
			IMethodBinding function = type.getFunctionalInterfaceMethod(), method = node.resolveMethodBinding();
			ITypeBinding[] given = function.getParameterTypes();
			List<String> names = new ArrayList<>(), values = new ArrayList<>();
			for (int i = 0; i < given.length; i++) names.add("a" + i + "_");
			String body;
			if (node instanceof CreationReference creation) {
				ITypeBinding made = creation.getType().resolveBinding();
				if (made.isArray()) body = "new " + type(made.getElementType()) + "[" + names.getFirst() + (isBoxed(given[0]) ? ".Value" : "") + "]" + "[]".repeat(made.getDimensions() - 1);
				else body = "new " + (isGeneric(made) && function.getReturnType().getTypeArguments().length == made.getTypeDeclaration().getTypeParameters().length ? named(made, "") + arguments(function.getReturnType()) : base(made)) + "(" + String.join(", ", passed(names, given, method, 0)) + ")";
			} else if (Modifier.isStatic(method.getModifiers())) {
				body = call(method, "", null, passed(names, given, method, 0));
			} else if (node instanceof SuperMethodReference) {
				body = call(method, "base", method.getDeclaringClass(), passed(names, given, method, 0));
			} else if (node instanceof ExpressionMethodReference e && (!(e.getExpression() instanceof Name n) || !(n.resolveBinding() instanceof ITypeBinding))) {
				body = call(method, e.getExpression() instanceof ThisExpression ? "this" : atom(e.getExpression()), e.getExpression().resolveTypeBinding(), passed(names, given, method, 0));
			} else {
				body = call(method, names.getFirst(), given[0].isCapture() || given[0].isTypeVariable() ? method.getDeclaringClass() : given[0], passed(names, given, method, 1));
			}
			if (function.getReturnType().getName().equals("void") && method != null && properties.getter(method) != null) body = "_ = " + body;
			return "(" + String.join(", ", names) + ") => " + body;
		}

		private List<String> passed(List<String> names, ITypeBinding[] given, IMethodBinding method, int from) {
			List<String> all = new ArrayList<>();
			for (int i = from; i < names.size(); i++) {
				ITypeBinding to = method.isVarargs() && i - from >= method.getParameterTypes().length - 1 ? null : method.getParameterTypes()[i - from];
				String text = names.get(i) + (to != null && to.isPrimitive() && isBoxed(given[i]) ? ".Value" : "");
				all.add(to != null && qualified(to).equals("java.lang.CharSequence") && qualified(given[i]).equals("java.lang.String") ? top("Sharpen", "Strings", false) + ".Chars(" + text + ")" : text);
			}
			return all;
		}
	}
}
