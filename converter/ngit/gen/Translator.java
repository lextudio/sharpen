package ngit.gen;

import java.io.IOException;
import java.nio.file.*;
import java.util.*;
import java.util.function.Consumer;
import java.util.stream.*;
import org.eclipse.jdt.core.JavaCore;
import org.eclipse.jdt.core.dom.*;

/**
 * Translates Java to C# regularly: the Java library stays what it is (a support library in C# has the same types and methods, in the
 * namespace Sharpen), only what .NET itself creates, throws or prints has the .NET type. All files are read first, because names and
 * visibility are decided for a method together with everything that overrides it.
 *
 * Usage: Translator (source folder) (target folder) (class path...)
 */
public final class Translator {
	private static final Map<String, String> TYPES = new HashMap<>();
	/** Static classes with the methods that the .NET type does not have. */
	private static final Map<String, String> HELPERS = new HashMap<>();
	private static final Set<String> VARIANT = Set.of("java.util.Comparator", "java.lang.Comparable", "java.lang.Iterable", "java.util.Iterator", "java.util.concurrent.Callable");
	private static final Set<String> KEYWORDS = Set.of(("abstract as base bool break byte case catch char checked class const continue decimal default delegate do double else enum event explicit extern false field "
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
				"java.lang.Double", "double?", "java.lang.reflect.Constructor", "Sharpen.Constructor", "java.lang.Enum", "Sharpen.Enum", "java.lang.Number", "object", "java.util.Random", "System.Random"};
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
	private final Set<String> missing = new TreeSet<>();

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
		int failed = 0;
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

	// ---- what is decided for all files together

	private static final int PRIVATE = 0, INTERNAL = 1, PROTECTED = 2, PUBLIC = 3;
	private static final String[] VISIBILITY = {"private", "internal", "protected internal", "public"};

	/** Protected members that their package uses from outside the family: only these need "internal" beside "protected". */
	private final Set<String> near = new HashSet<>();

	private void uses(CompilationUnit unit) {
		unit.accept(new ASTVisitor() {
			@Override
			public boolean visit(ClassInstanceCreation node) {
				if (node.getAnonymousClassDeclaration() == null) use(node, node.resolveConstructorBinding(), null, false);
				return true;
			}

			@Override
			public boolean visit(SimpleName node) {
				IBinding binding = node.resolveBinding();
				if (node.isDeclaration() || !(binding instanceof IMethodBinding || binding instanceof IVariableBinding v && v.isField())) return true;
				Expression of = switch (node.getParent()) {
					case MethodInvocation call when call.getName() == node -> call.getExpression();
					case FieldAccess access when access.getName() == node -> access.getExpression();
					case QualifiedName name when name.getName() == node -> name.getQualifier();
					case ExpressionMethodReference reference when reference.getName() == node -> reference.getExpression();
					default -> null;
				};
				if (node.getParent() instanceof MethodDeclaration || node.getParent() instanceof VariableDeclarationFragment d && d.getName() == node) return true;
				use(node, binding, of == null || of instanceof ThisExpression ? null : of.resolveTypeBinding(), true);
				return true;
			}

			private void use(ASTNode at, IBinding member, ITypeBinding of, boolean inherited) {
				if (member == null || !Modifier.isProtected(member.getModifiers())) return;
				ITypeBinding owner = member instanceof IMethodBinding m ? m.getDeclaringClass() : ((IVariableBinding) member).getDeclaringClass();
				owner = owner.getErasure().getTypeDeclaration();
				for (ASTNode node = at; node != null; node = node.getParent()) {
					ITypeBinding type = node instanceof AbstractTypeDeclaration d ? d.resolveBinding() : node instanceof AnonymousClassDeclaration a ? a.resolveBinding() : null;
					if (type == null) continue;
					if (type.getErasure().getTypeDeclaration().isEqualTo(owner)) return;
					if (inherited && type.isSubTypeCompatible(owner) && (of == null || Modifier.isStatic(member.getModifiers()) || of.getErasure().isSubTypeCompatible(type.getErasure()))) return;
					if (isMoved(type)) break;
				}
				near.add(member instanceof IMethodBinding m ? m.isConstructor() ? m.getMethodDeclaration().getKey() : root(m) : ((IVariableBinding) member).getVariableDeclaration().getKey());
			}
		});
	}

	private String shown(int level, IBinding member) {
		if (level != PROTECTED || PUBLISHED.isEmpty() || near.contains(member instanceof IMethodBinding m ? m.isConstructor() ? m.getMethodDeclaration().getKey() : root(m) : ((IVariableBinding) member).getVariableDeclaration().getKey())) return VISIBILITY[level];
		return member instanceof IMethodBinding m && !m.isConstructor() && !groupOfLibrary(m) ? VISIBILITY[level] : "protected";
	}

	private void prepare() {
		List<IMethodBinding> methods = new ArrayList<>();
		List<ITypeBinding> types = new ArrayList<>();
		for (Unit unit : units) {
			if (unit.ast.types().isEmpty()) continue;
			String namespace = home(((AbstractTypeDeclaration) unit.ast.types().getFirst()).resolveBinding());
			for (String part = namespace; part.contains("."); part = part.substring(0, part.lastIndexOf('.')))
				namespaces.computeIfAbsent(part.substring(0, part.lastIndexOf('.')), _ -> new HashSet<>()).add(part.substring(part.lastIndexOf('.') + 1));
			for (Object type : unit.ast.types()) namespaces.computeIfAbsent(namespace, _ -> new HashSet<>()).add(simple(((AbstractTypeDeclaration) type).resolveBinding()));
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

				private boolean add(ITypeBinding type) {
					types.add(type);
					Collections.addAll(methods, type.getDeclaredMethods());
					return true;
				}
			});
		}
		for (ITypeBinding type : types) {
			int own = type.isAnonymous() || type.isLocal() ? INTERNAL : Math.max(INTERNAL, visibility(type.getModifiers(), isInInterface(type)));
			if (!type.isAnonymous() && !type.isLocal() && PUBLISHED.containsKey("V" + path(type.getTypeDeclaration()))) own = PUBLIC;
			typeVisibility.put(type.getKey(), own == PROTECTED && type.getDeclaringClass() != null && isGeneric(type.getDeclaringClass()) ? PUBLIC : own);
		}
		for (IMethodBinding method : methods) {
			if (method.isConstructor() || Modifier.isStatic(method.getModifiers()) || Modifier.isPrivate(method.getModifiers())) continue;
			for (ITypeBinding base : allBases(method.getDeclaringClass()))
				for (IMethodBinding other : base.getDeclaredMethods())
					if (overrides(method, other)) groups.put(root(method), root(other));
			// Two bases without a relation can have the same method, which one method of the class then implements for both. That is covered by overriding both.
		}
		for (Unit unit : units) uses(unit.ast);
		for (IMethodBinding method : methods) {
			int own = visibility(method.getModifiers(), method.getDeclaringClass().isInterface());
			if (own == PRIVATE && (Arrays.stream(method.getDeclaringClass().getDeclaredTypes()).anyMatch(Translator::isMoved) || method.getDeclaringClass().isNested() || isGeneric(method.getDeclaringClass()))) own = INTERNAL;
			if (own == INTERNAL && !Modifier.isPrivate(method.getModifiers()) && !method.getDeclaringClass().isAnonymous() && !method.getDeclaringClass().isLocal() && PUBLISHED.containsKey("V" + path(method.getDeclaringClass().getTypeDeclaration()) + "#" + (method.isConstructor() ? ".ctor" : pascal(method.getName())) + "/" + method.getParameterTypes().length)) own = PUBLIC;
			if (own == INTERNAL && !method.isConstructor() && !Modifier.isPrivate(method.getModifiers()) || PUBLISHED.containsKey("I" + path(method.getDeclaringClass().getTypeDeclaration()) + "#" + method.getName())) near.add(root(method));
			visibility.merge(root(method), own, Math::max);
		}
		for (IMethodBinding method : methods) {
			if (method.isConstructor()) continue;
			ITypeBinding type = method.getDeclaringClass();
			String name = pascal(method.getName());
			if (!type.isAnonymous() && !type.isLocal() && !PUBLISHED.isEmpty() && groupOfLibrary(method)) {
				String known = PUBLISHED.getOrDefault("M" + path(type.getTypeDeclaration()) + "#" + name + "/" + method.getParameterTypes().length, PUBLISHED.get("M" + path(type.getTypeDeclaration()) + "#" + name));
				if (known != null) methodNames.putIfAbsent(root(method), known);
				String property = PUBLISHED.get("P" + path(type.getTypeDeclaration()) + "#" + name);
				if (property != null && method.getParameterTypes().length == 0 && method.getTypeParameters().length == 0 && !method.getReturnType().getName().equals("void")) properties.putIfAbsent(root(method), property);
			}
			Set<String> taken = new HashSet<>();
			taken.add(simple(type));
			for (ITypeBinding nested : type.getDeclaredTypes()) taken.add(simple(nested));
			for (IVariableBinding field : type.getDeclaredFields()) taken.add(fieldName(field));
			// "dispose()" of Java does not mean close, as Dispose does for "using".
			if (taken.contains(name) || name.equals("Dispose") && method.getParameterTypes().length == 0) methodNames.put(root(method), "Do" + name);
		}
		// A property needs a name that nothing else has in any of the types of the methods that override each other.
		for (IMethodBinding method : methods) {
			String property = method.isConstructor() ? null : properties.get(root(method));
			if (property == null) continue;
			ITypeBinding type = method.getDeclaringClass();
			boolean taken = !groupOfLibrary(method) || simple(type).equals(property) || method.getReturnType().isTypeVariable() && type.isInterface();
			List<IVariableBinding> covered = new ArrayList<>();
			for (ITypeBinding one : Stream.concat(Stream.of(type), allBases(type).stream()).toList()) {
				if (!one.getTypeDeclaration().isFromSource()) continue;
				for (ITypeBinding nested : one.getDeclaredTypes()) taken |= simple(nested).equals(property);
				for (IVariableBinding field : one.getDeclaredFields()) {
					if (!fieldName(field).equals(property)) continue;
					// A field that nobody outside sees gives its name to the property
					if (Modifier.isPublic(field.getModifiers()) || Modifier.isProtected(field.getModifiers())) taken = true; else covered.add(field);
				}
				for (IMethodBinding other : one.getDeclaredMethods()) taken |= !other.isConstructor() && !root(other).equals(root(method)) && (properties.containsKey(root(other)) ? property.equals(properties.get(root(other))) : methodName(other).equals(property));
			}
			if (taken) dropped.add(root(method)); else for (IVariableBinding field : covered) FIELDS.put(field.getVariableDeclaration().getKey(), property + "_");
		}
		properties.keySet().removeAll(dropped);
		list(types);
		retype(methods);
		// The names must be known before anything is written.
		if (System.getProperty("onlyLists") != null) return;
		System.out.println("Properties: " + properties.size() + ", not possible: " + dropped.size());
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

	private final Map<String, String> properties = new HashMap<>();
	private final Set<String> dropped = new HashSet<>();

	/** The types of the parameters and of the result in the published library, where they are others; the last is the result. */
	private final Map<String, String[]> retyped = new HashMap<>();

	private String[] retyped(IMethodBinding method) {
		return retyped.isEmpty() ? null : retyped.get(method.isConstructor() ? method.getMethodDeclaration().getKey() : root(method));
	}

	private String published(IMethodBinding method, int i) {
		String[] all = retyped(method);
		return all == null || i >= all.length - 1 && i >= 0 ? null : i < 0 ? all[all.length - 1] : all[i];
	}

	private static String erased(ITypeBinding type) {
		if (type.isArray()) return erased(type.getElementType()) + "[]".repeat(type.getDimensions());
		ITypeBinding one = type.getErasure();
		return one.isPrimitive() || !one.getTypeDeclaration().isFromSource() || one.isLocal() || one.isAnonymous() ? one.getQualifiedName() : path(one.getTypeDeclaration());
	}

	private static String erasedParameters(IMethodBinding method) {
		return Arrays.stream(method.getMethodDeclaration().getParameterTypes()).map(Translator::erased).collect(Collectors.joining(","));
	}

	/** All types and members with their own names, for the program that finds the published ones. */
	private void list(List<ITypeBinding> types) {
		String to = System.getProperty("list");
		if (to == null) return;
		List<String> lines = new ArrayList<>();
		for (ITypeBinding type : types) {
			if (type.isAnonymous() || type.isLocal() || type.getBinaryName() == null || type.getBinaryName().matches(".*\\$\\d.*")) continue;
			String own = path(type.getTypeDeclaration());
			lines.add(own + "\ttype\t" + (type.isInterface() ? "interface" : type.isEnum() ? "enum" : "class") + "\t\t");
			for (IMethodBinding method : type.getDeclaredMethods()) lines.add(own + "\t" + (method.isConstructor() ? "ctor\t.ctor" : "method\t" + pascal(method.getName())) + "\t" + erasedParameters(method) + "\t" + (method.isConstructor() ? "" : erased(method.getReturnType())));
			for (IVariableBinding field : type.getDeclaredFields()) lines.add(own + "\tfield\t" + field.getName() + "\t\t" + erased(field.getType()));
		}
		try { Files.write(Path.of(to), lines); } catch (IOException e) { throw new java.io.UncheckedIOException(e); }
	}

	private void retype(List<IMethodBinding> methods) {
		String to = System.getProperty("dump");
		List<String> lines = new ArrayList<>();
		Set<String> fixed = new HashSet<>();
		for (IMethodBinding method : methods) {
			ITypeBinding type = method.getDeclaringClass();
			if (type.isAnonymous() || type.isLocal() || type.isInterface() && type.getFunctionalInterfaceMethod() != null && !method.isConstructor() && Modifier.isAbstract(method.getModifiers()) || !groupOfLibrary(method)) {
				if (!method.isConstructor() && !(type.isAnonymous() || type.isLocal())) fixed.add(root(method));
				if (!groupOfLibrary(method)) fixed.add(root(method));
				continue;
			}
			String id = path(type.getTypeDeclaration()) + "\t" + (method.isConstructor() ? ".ctor" : pascal(method.getName())) + "\t" + erasedParameters(method);
			lines.add(id + "\t" + (method.isConstructor() ? "" : erased(method.getReturnType())) + "\t" + (method.isConstructor() ? "" : methodName(method)) + "\t" + (!method.isConstructor() && isProperty(method)) + "\t" + method.getModifiers() + "\t" + (method.isConstructor() ? "" : method.getReturnType().getName()) + "\t" + Arrays.stream(method.getParameterTypes()).map(ITypeBinding::getName).collect(Collectors.joining(";")));
			String known = PUBLISHED.get("R" + id.replace('\t', '#'));
			if (known == null) continue;
			String[] all = known.split(";", -1);
			for (int i = 0; i < all.length; i++) if (all[i].isEmpty()) all[i] = null;
			if (method.isVarargs()) all[all.length - 2] = null;
			retyped.putIfAbsent(method.isConstructor() ? method.getMethodDeclaration().getKey() : root(method), all);
		}
		retyped.keySet().removeAll(fixed);
		if (to != null) try { Files.write(Path.of(to), lines); } catch (IOException e) { throw new java.io.UncheckedIOException(e); }
		System.out.println("Methods with published types: " + retyped.size());
	}

	/** How the file that is written names a type. */
	private java.util.function.Function<ITypeBinding, String> elements;

	private static String published(String type, String otherwise) {
		if (type == null) return otherwise;
		return "EGCOBN".indexOf(type.charAt(0)) >= 0 && type.charAt(1) == ':' ? "global::" + type.substring(2).replace('+', '.') : type.startsWith("L:") ? type.substring(2).replace('+', '.').replace("Org.BouncyCastle", "global::Org.BouncyCastle") : type;
	}

	/** From the type of Java to the published one. */
	private String sent(String text, ITypeBinding java, String as) {
		if (as == null) return text;
		if (as.startsWith("E:") || as.startsWith("C:")) return "(" + published(as, null) + ")(" + text + ")";
		if (as.startsWith("G:")) return published(as, null) + ".GetInstance(" + text + ")";
		if (as.startsWith("O:")) return "Sharpen.NetTypes.ToOctets(" + text + ")";
		if (as.startsWith("B:")) return "Sharpen.NetTypes.ToBits(" + text + ")";
		if (as.startsWith("N:")) return "Sharpen.NetTypes.ToInteger(" + text + ")";
		if (as.startsWith("L:")) {
			String net = published(as, null), of = net.substring(net.indexOf('<')), java_ = java.getErasure().getName();
			if (text.equals("null")) return "null";
			if (net.contains("IDictionary")) return "Sharpen.NetCollections.ToDictionary" + of + "(" + text + ")";
			if (net.contains("ISet")) return "Sharpen.NetCollections.ToSet" + of + "(" + text + ")";
			return "Sharpen.NetCollections.ToList" + (java_.equals("Iterator") ? of.substring(0, of.length() - 1) + ", " + (java.isParameterizedType() ? elements.apply(java.getTypeArguments()[0]) : "object") + ">" : of) + "(" + text + ")";
		}
		return switch (as) {
			case "System.IO.Stream" -> text.equals("null") ? "(System.IO.Stream)null" : text;
			case "System.DateTime", "System.DateTime?" -> "Sharpen.NetTypes.To" + (as.endsWith("?") ? "Nullable" : "") + "DateTime(" + text + ")";
			case "uint", "ulong", "ushort" -> "unchecked((" + as + ")(" + text + "))";
			default -> "(" + as + ")(object)(" + text + ")";
		};
	}

	/** From the published type to that of Java. */
	private String received(String text, ITypeBinding java, String as) {
		if (as == null) return text;
		String own = java.isPrimitive() ? java.getName() : java.isArray() ? java.getElementType().getName() + "[]".repeat(java.getDimensions()) : "";
		if (as.startsWith("E:")) return "((" + own + ")" + text + ")";
		if (as.startsWith("C:")) return text;
		if (as.startsWith("O:") || as.startsWith("B:")) return "Sharpen.NetTypes.ToBytes(" + text + ")";
		if (as.startsWith("N:")) return "Sharpen.NetTypes.ToBigInteger(" + text + ")";
		if (as.startsWith("G:")) return elements.apply(java) + ".GetInstance(" + text + ")";
		if (as.startsWith("L:")) return "Sharpen.NetCollections.From(" + text + ", (" + elements.apply(java) + ")null)";
		return switch (as) {
			case "System.IO.Stream" -> "Sharpen." + java.getErasure().getName() + ".From(" + text + ")";
			case "System.DateTime", "System.DateTime?" -> "Sharpen.NetTypes.ToDate(" + text + ")";
			case "uint", "ulong", "ushort" -> "unchecked((" + own + ")(" + text + "))";
			default -> "((" + own + ")(object)" + text + ")";
		};
	}

	private boolean isProperty(IMethodBinding method) {
		return !method.isConstructor() && properties.containsKey(root(method));
	}

	/** Whether the method overrides none of the Java library, whose name would stay. */
	private boolean groupOfLibrary(IMethodBinding method) {
		for (ITypeBinding base : allBases(method.getDeclaringClass())) if (base.getPackage() != null && !base.getPackage().getName().startsWith("org.bouncycastle"))
			for (IMethodBinding other : base.getDeclaredMethods()) if (overrides(method, other)) return false;
		return true;
	}

	/** Fields that have another name because a property has theirs. */
	private static final Map<String, String> FIELDS = new HashMap<>();

	private static String fieldName(IVariableBinding field) {
		if (FIELDS.containsKey(field.getVariableDeclaration().getKey())) return FIELDS.get(field.getVariableDeclaration().getKey());
		ITypeBinding type = field.getDeclaringClass();
		String known = type == null || type.isAnonymous() || type.isLocal() || PUBLISHED.isEmpty() || type.getPackage() == null ? null : PUBLISHED.get("M" + path(type.getTypeDeclaration()) + "#" + field.getName());
		return known != null ? known : field.getName();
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
			int to = level == PROTECTED && (one.getDeclaringClass() == null || isGeneric(one.getDeclaringClass())) ? PUBLIC : level;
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

	/** A type in another one in Java that is published beside it. */
	private static boolean isMoved(ITypeBinding type) {
		if (PUBLISHED.isEmpty() || type.getDeclaringClass() == null || type.isLocal() || type.isAnonymous() || type.getPackage() == null || !type.getPackage().getName().startsWith("org.bouncycastle")) return false;
		String known = PUBLISHED.get("T" + path(type.getTypeDeclaration()));
		return known != null && !known.contains("+");
	}

	private static String simple(ITypeBinding type) {
		String name = type.getTypeDeclaration().getName();
		name = name.contains("<") ? name.substring(0, name.indexOf('<')) : name;
		if (PUBLISHED.isEmpty() || type.isLocal() || type.isAnonymous() || type.getPackage() == null || !type.getPackage().getName().startsWith("org.bouncycastle")) return name;
		String known = PUBLISHED.get("T" + path(type.getTypeDeclaration()));
		if (known != null) return known.substring(Math.max(known.lastIndexOf('.'), known.lastIndexOf('+')) + 1);
		return (type.isInterface() ? "I" : "") + cased(name);
	}

	private static String pascal(String name) {
		return Character.toUpperCase(name.charAt(0)) + name.substring(1);
	}

	private static String identifier(String name) {
		return KEYWORDS.contains(name) ? "@" + name : name;
	}

	/** The names that the published library has, from names.tsv. */
	private static final Map<String, String> PUBLISHED = new HashMap<>();

	static {
		String file = System.getProperty("names");
		if (file != null) try (Stream<String> lines = Files.lines(Path.of(file))) {
			lines.map(l -> l.split("\t")).forEach(p -> PUBLISHED.put(p[0] + String.join("#", Arrays.copyOfRange(p, 1, p.length - 1)), p[p.length - 1]));
		} catch (IOException e) {
			throw new java.io.UncheckedIOException(e);
		}
	}

	/** The namespace of a package: that of its published types, or the one below that of the package around it. */
	private static String published(String namespace) {
		String known = PUBLISHED.get("N" + namespace);
		if (known != null || !namespace.contains(".")) return known != null ? known : namespace;
		int dot = namespace.lastIndexOf('.');
		return published(namespace.substring(0, dot)) + namespace.substring(dot);
	}

	private static String path(ITypeBinding type) {
		String own = type.getName().replaceAll("<.*", "");
		return type.getDeclaringClass() != null ? path(type.getDeclaringClass().getTypeDeclaration()) + "+" + own : namespace(type.getPackage().getName()) + "." + own;
	}

	/** The namespace of a type that is not in another one. */
	private static String home(ITypeBinding type) {
		switch (qualified(type)) {
			case "java.math.BigInteger": return "Org.BouncyCastle.Math";
			case "java.security.SecureRandom": return "Org.BouncyCastle.Security";
			default: break;
		}
		String in = namespace(type.getPackage().getName());
		if (PUBLISHED.isEmpty() || in.equals("Sharpen")) return in;
		String known = PUBLISHED.get("T" + path(type.getTypeDeclaration()));
		return known != null ? known.substring(0, known.lastIndexOf('.')) : published(in);
	}

	/** As the published names are written: PGPKey is PgpKey. */
	private static String cased(String name) {
		return java.util.regex.Pattern.compile("[A-Z][A-Z0-9]+(?![a-z])|[A-Z][A-Z0-9]*(?=[A-Z][a-z])").matcher(name).replaceAll(m -> {
			String one = m.group(), known = PUBLISHED.get("A" + one);
			return known != null ? known : one.length() < 3 ? one : one.charAt(0) + one.substring(1).toLowerCase(Locale.ROOT);
		});
	}

	static String namespace(String name) {
		if (!name.startsWith("org.bouncycastle")) return "Sharpen";
		String rest = name.substring("org.bouncycastle".length());
		if (rest.startsWith(".lib")) rest = rest.substring(4);
		return "Org.BouncyCastle" + Arrays.stream(rest.split("\\.")).filter(p -> !p.isEmpty()).map(p -> "." + pascal(p)).collect(Collectors.joining());
	}

	private String methodName(IMethodBinding method) {
		if (isObjectMethod(method, "equals", 1)) return "Equals";
		if (isObjectMethod(method, "hashCode", 0)) return "GetHashCode";
		if (isObjectMethod(method, "toString", 0)) return "ToString";
		if (method.getName().equals("read") && method.getParameterTypes().length > 0 && Stream.concat(Stream.of(method.getDeclaringClass()), allBases(method.getDeclaringClass()).stream()).anyMatch(t -> qualified(t).equals("java.io.InputStream"))) return "ReadInto";
		String property = properties.get(root(method));
		return property != null ? property : methodNames.getOrDefault(root(method), pascal(method.getName()));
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
		private final List<String> moved = new ArrayList<>();
		private boolean inBases;
		private final Map<String, String> locals = new HashMap<>(), localClasses = new HashMap<>();
		private final Map<String, List<IVariableBinding>> localCaptures = new HashMap<>();
		private final TreeMap<Integer, Comment> comments = new TreeMap<>();
		private Scope scope;
		private ITypeBinding returns;
		private MethodDeclaration method;
		private int anonymous;

		private final Unit unit;

		File(Unit unit) {
			this.unit = unit;
			ast = unit.ast;
			source = unit.text;
			namespace = ast.types().isEmpty() ? "" : home(((AbstractTypeDeclaration) ast.types().getFirst()).resolveBinding());
			for (Object comment : ast.getCommentList()) comments.put(((Comment) comment).getStartPosition(), (Comment) comment);
		}

		String translate() {
			elements = this::type;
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
				from = declaration.getStartPosition() + declaration.getLength();
			}
			for (String text : moved) types.append("\n").append(text);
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
				if (text.startsWith("/**") && text.length() > 4) text = "/*" + text.substring(3);
				all.append(text.lines().map(l -> l.strip()).map(l -> l.startsWith("*") ? " " + l : l).collect(Collectors.joining("\n"))).append("\n");
				i.remove();
			}
			return all.toString();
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
			// The published library works with the class, and with the interface only where something is parsed.
			if (!PUBLISHED.isEmpty() && suffix.isEmpty() && !inBases && !(method != null && unit.path().toString().endsWith("ASN1TaggedObject.java") && method.getName().getIdentifier().startsWith("parse")) && !(scope != null && scope.type.isAnonymous() && Arrays.stream(scope.type.getInterfaces()).anyMatch(i -> i.getName().endsWith("Parser"))) && !unit.path().toString().matches(".*(Parser|ConstructedBitStream|ConstructedOctetStream|InputStreamTest|LongDefiniteLengthParserTest|ASN1Util|InMemoryRepresentable|ASN1Encodable)\\.java") && qualified(declaration).equals("org.bouncycastle.asn1.ASN1Encodable")) return top("Org.BouncyCastle.Asn1", "Asn1Encodable", false);
			if (!PUBLISHED.isEmpty() && suffix.isEmpty() && !inBases && !unit.path().toString().matches(".*(ASN1|DER)BitString\\.java") && qualified(declaration).equals("org.bouncycastle.asn1.ASN1BitString")) return top("Org.BouncyCastle.Asn1", "DerBitString", false);
			if (outer == null || isMoved(declaration)) return top(declaration, suffix);
			String before = isStaticType(declaration) ? plain(outer) : named(outer, "") + arguments(outer);
			return before + "." + simple(declaration) + suffix;
		}

		/** For static members: these of a generic class are in a class of the same name without parameters. */
		private String plain(ITypeBinding type) {
			String helper = HELPERS.get(qualified(type));
			if (helper != null) return top("Sharpen", helper, false);
			return named(type.getTypeDeclaration().getErasure(), "");
		}

		private String top(ITypeBinding type, String suffix) {
			return top(home(type), simple(type) + suffix, isGeneric(type));
		}

		private String top(String in, String name, boolean generic) {
			String full = in + "." + name;
			// The published library has a namespace of that name
			if (full.equals("Sharpen.Collections") && namespace.startsWith("Org.BouncyCastle.Utilities")) return full;
			boolean hidden = !in.equals(namespace) && namespaces.getOrDefault(namespace, Set.of()).contains(name);
			for (Scope at = scope; at != null && !hidden; at = at.parent) {
				if (at.memberNames == null) names(at);
				hidden = (at.memberNames.contains(name) || at.typeNames.contains(name)) && !(simple(at.type).equals(name) && in.equals(namespace));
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
				for (ITypeBinding nested : type.getDeclaredTypes()) of.typeNames.add(simple(nested));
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

		// ---- declarations of types

		private void declare(AbstractTypeDeclaration node, String comment, List<String> into) {
			ITypeBinding type = node.resolveBinding();
			Scope own = new Scope(type, scope, node);
			own.hasOuter = !isStaticType(type) && type.isNested() && (!type.isLocal() || !scope.isStatic);
			if (type.isLocal()) own.captured.addAll(localCaptures.get(type.getKey()));
			scope = own;
			MethodDeclaration savedMethod = method;
			String name = type.isLocal() ? localClasses.get(type.getKey()) : simple(type);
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
					scope.members.add(comments(from, constant.getName().getStartPosition()) + "public static readonly " + name + " " + identifier(fieldName(constant.resolveVariable())) + " = (" + name + ")" + create + ".Init(\"" + id + "\", " + constants.size() + ");\n");
					constants.add(identifier(fieldName(constant.resolveVariable())));
					from = constant.getStartPosition() + constant.getLength();
				}
				scope.members.add("private static readonly " + name + "[] values_ = { " + String.join(", ", constants) + " };\n");
				scope.members.add("public static " + name + "[] Values() {\n\treturn (" + name + "[])values_.Clone();\n}\n");
				scope.members.add("public static " + name + " ValueOf(string name) {\n\treturn (" + name + ")Sharpen.Enum.ValueOf(typeof(" + name + "), name);\n}\n");
				scope.isStatic = false;
			}
			String text = body(name, type, body, from, node.getStartPosition() + node.getLength());
			boolean isInterface = type.isInterface();
			boolean hasAbstract = type.isEnum() && Arrays.stream(type.getDeclaredMethods()).anyMatch(m -> Modifier.isAbstract(m.getModifiers()));
			String kind = isInterface ? "partial interface " : (Modifier.isAbstract(type.getModifiers()) || hasAbstract ? "abstract " : Modifier.isFinal(type.getModifiers()) && !type.isEnum() ? "sealed " : "") + (type.isLocal() ? "class " : "partial class ");
			String visible = VISIBILITY[typeVisibility.getOrDefault(type.getKey(), INTERNAL)] + " ";
			StringBuilder all = new StringBuilder(comment);
			all.append(visible + kind + name + parameters(type.getTypeParameters()) + bases(type) + constraints(type.getTypeParameters()) + " {\n" + text + "}\n");
			List<String> shared = own.shared;
			scope = own.parent;
			method = savedMethod;
			into.add(all.toString());
			if (!shared.isEmpty()) into.add(visible + "static partial class " + name + " {\n" + indent(String.join("\n", shared)) + "}\n");
			if (isInterface && type.getFunctionalInterfaceMethod() != null) into.add(forLambda(type, visible, name));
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
			return visible + "sealed class " + name + "Lambda" + generic + "(" + function + " body) : " + name + generic + constraints(type.getTypeParameters()) + " {\n\tpublic " + result + " " + methodName(method) + (isProperty(method) ? " => body();\n}\n" : methodParameters(method, false) + list + methodParameters(method, true) + " {\n\t\t"
					+ (result.equals("void") ? "" : "return ") + "body(" + names + ");\n\t}\n}\n");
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
			for (ITypeBinding base : type.getInterfaces()) {
				inBases = qualified(base).equals("org.bouncycastle.asn1.ASN1Encodable");
				if (!qualified(base).equals("java.io.Serializable") && !qualified(base).equals("java.lang.Cloneable")) all.add(type(base));
				inBases = false;
			}
			// A default method that the class now has itself is taken from the class only if the class names the interface again.
			if (!type.isInterface() && type.getSuperclass() != null) {
				for (ITypeBinding base : allInterfaces(type.getSuperclass()))
					for (IMethodBinding method : base.getDeclaredMethods())
						if (Modifier.isDefault(method.getModifiers()))
							for (IMethodBinding own : type.getDeclaredMethods())
								if (overrides(own, method) && overridden(own) == null && !all.contains(type(base))) all.add(type(base));
			}
			if (isException(type) && Arrays.stream(type.getDeclaredMethods()).anyMatch(m -> isObjectMethod(m, "getCause", 0))) all.add("Sharpen.HasCause");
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
						declare(nested, comment, isMoved(nested.resolveBinding()) ? moved : scope.sink());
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
			if (!forStatic.isEmpty()) (isGeneric(type) ? scope.shared : scope.members).add("static " + name + "() {\n" + indent(forStatic.toString()) + "}\n");
			List<String> made = new ArrayList<>();
			if (!type.isInterface() && !type.isAnonymous()) {
				for (MethodDeclaration constructor : constructors) made.add(constructor(name, constructor, before.get(constructor)));
				if (constructors.isEmpty() && (scope.hasOuter || !scope.captured.isEmpty() || !scope.init.isEmpty()))
					made.add((Modifier.isAbstract(type.getModifiers()) ? "protected " : "public ") + name + "(" + String.join(", ", hiddenParameters()) + ")" + superCall(List.of(), null) + " {\n" + indent(start()) + "}\n");
				scope.members.addAll(constructorAt < 0 ? scope.members.size() : constructorAt, made);
			}
			if (!scope.init.isEmpty()) scope.members.add("private void Init_() {\n" + indent(scope.init.toString()) + "}\n");
			for (IVariableBinding variable : scope.captured) scope.members.add("internal readonly " + type(variable.getType()) + " val_" + variable.getName() + ";\n");
			if (scope.hasOuter) scope.members.add("internal readonly " + outerType(scope) + " outer_;\n");
			comments(from, end);
			return indent(String.join("\n", scope.members));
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
			String unpacked = unpack(node);
			String text = (start ? start() : "") + unpacked + statements(statements.subList(skip, statements.size()), node.getBody());
			return comment + shown(level, node.resolveBinding()) + " " + name + "(" + String.join(", ", parameters) + ")" + call + " {\n" + indent(text) + "}\n";
		}

		private List<String> declared(MethodDeclaration node) {
			List<String> all = new ArrayList<>();
			int wildcards = 0;
			for (Object o : node.parameters()) {
				SingleVariableDeclaration parameter = (SingleVariableDeclaration) o;
				IVariableBinding variable = parameter.resolveBinding();
				String type = type(variable.getType());
				if (!node.isConstructor() && isOpen(variable.getType())) type = opened(variable.getType(), wildcards++);
				String as = published(node.resolveBinding(), all.size());
				if (as != null) {
					type = published(as, null);
					given.put(variable.getVariableDeclaration().getKey(), local(variable));
					// For what a constructor gives to another one; the others see the variable of unpack.
					locals.put(variable.getVariableDeclaration().getKey(), received(local(variable), variable.getType(), as));
					all.add(type + " " + given.get(variable.getVariableDeclaration().getKey()));
					continue;
				}
				all.add((parameter.isVarargs() ? "params " : "") + type + " " + local(variable));
			}
			return all;
		}

		/** Java accepts a List of a subclass, for which C# needs a type parameter. */
		private boolean isOpen(ITypeBinding type) {
			if (!type.isParameterizedType() || type.getTypeArguments().length == 0 || VARIANT.contains(qualified(type)) || qualified(type).startsWith("java.util.function.")) return false;
			if (type.getTypeDeclaration().getFunctionalInterfaceMethod() != null) return false;
			ITypeBinding last = type.getTypeArguments()[type.getTypeArguments().length - 1];
			return !TYPES.containsKey(qualified(type)) && last.isWildcardType() && (last.getBound() == null || last.isUpperbound());
		}

		private String opened(ITypeBinding type, int number) {
			String text = type(type);
			ITypeBinding last = type.getTypeArguments()[type.getTypeArguments().length - 1];
			String bound = type(last.getBound() != null ? last.getBound() : type.getTypeDeclaration().getTypeParameters()[type.getTypeArguments().length - 1].getErasure());
			return text.substring(0, text.length() - 1 - bound.length()) + "T" + number + "_>";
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
					String name = "T" + (names.size() - method.getTypeParameters().length) + "_";
					names.add(name);
					ITypeBinding[] arguments = type.getTypeArguments();
					ITypeBinding bound = arguments[arguments.length - 1].getBound();
					if (bound == null) bound = type.getTypeDeclaration().getTypeParameters()[arguments.length - 1].getErasure();
					String text = type(bound);
					if (text.equals("object")) continue;
					if (bound.isInterface()) text = "class, " + text;
					if (!text.endsWith("?") && !text.equals("string")) bounds.add(" where " + name + " : " + text);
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
					if (all.stream().noneMatch(m -> overrides(m, method) || overrides(method, m))) all.add(method);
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
			// An interface of the base class may declare the same method.
			for (ITypeBinding at = type.getSuperclass(); at != null; at = at.getSuperclass())
				for (IMethodBinding stub : stubs(at)) if (stub.isSubsignature(method)) return stub;
			return null;
		}

		private boolean isOurs(ITypeBinding type) {
			return type.getTypeDeclaration().isFromSource();
		}

		private String signature(IMethodBinding method, List<String> names) {
			StringBuilder all = new StringBuilder("(");
			int wildcards = 0;
			for (int i = 0; i < method.getParameterTypes().length; i++) {
				ITypeBinding type = method.getParameterTypes()[i];
				all.append(i == 0 ? "" : ", ").append(published(method, i) != null ? published(published(method, i), null) : isOpen(type) ? opened(type, wildcards++) : type(type)).append(" a" + i);
				names.add("a" + i);
			}
			return all.append(")").toString();
		}

		private void bridges(ITypeBinding type) {
			if (type.isInterface()) {
				// Two interfaces with the same method: a call would be ambiguous without one of its own.
				List<IMethodBinding> seen = new ArrayList<>();
				for (ITypeBinding base : allInterfaces(type))
					for (IMethodBinding method : base.getDeclaredMethods()) {
						if (!Modifier.isAbstract(method.getModifiers()) || isOfObject(method)) continue;
						if (seen.stream().anyMatch(m -> m.isSubsignature(method) && !allInterfaces(m.getDeclaringClass()).contains(base) && !allInterfaces(base).contains(m.getDeclaringClass())) && Arrays.stream(type.getDeclaredMethods()).noneMatch(m -> m.isSubsignature(method))) {
							String text = "new " + result(method) + " " + methodName(method) + (isProperty(method) ? " { get; }\n" : methodParameters(method, false) + signature(method, new ArrayList<>()) + ";\n");
							if (!scope.members.contains(text)) scope.members.add(text);
						}
						seen.add(method);
					}
				for (IMethodBinding own : type.getDeclaredMethods()) {
					if (Modifier.isStatic(own.getModifiers()) || Modifier.isPrivate(own.getModifiers()) || isOfObject(own)) continue;
					for (ITypeBinding base : allInterfaces(type))
						for (IMethodBinding other : base.getDeclaredMethods())
							if (overrides(own, other) && (Modifier.isDefault(own.getModifiers()) || !type(own.getReturnType()).equals(type(other.getReturnType())))) bridge(other, base);
				}
				return;
			}
			for (IMethodBinding stub : stubs(type)) {
				List<String> names = new ArrayList<>();
				scope.members.add("public abstract " + result(stub) + " " + methodName(stub) + (isProperty(stub) ? " { get; }\n" : methodParameters(stub, false) + signature(stub, names) + methodParameters(stub, true) + ";\n"));
			}
			for (ITypeBinding base : newInterfaces(type))
				for (IMethodBinding method : base.getDeclaredMethods()) {
					if (Modifier.isStatic(method.getModifiers()) || Modifier.isPrivate(method.getModifiers()) || isOfObject(method)) continue;
					IMethodBinding own = implementation(type, method);
					if (own != null && !type(own.getReturnType()).equals(type(method.getReturnType()))) bridge(method, base);
				}
		}

		private String result(IMethodBinding method) {
			return published(published(method, -1), type(method.getReturnType()));
		}

		/** Variables with the types of Java for parameters that have others. */
		private String unpack(MethodDeclaration node) {
			StringBuilder all = new StringBuilder();
			IMethodBinding method = node.resolveBinding();
			for (int i = 0; i < node.parameters().size(); i++) {
				String as = published(method, i);
				if (as == null) continue;
				IVariableBinding variable = ((SingleVariableDeclaration) node.parameters().get(i)).resolveBinding();
				String key = variable.getVariableDeclaration().getKey(), name = given.get(key);
				locals.put(key, name.replace("@", "") + "_");
				all.append(type(variable.getType()) + " " + name.replace("@", "") + "_ = " + received(name, variable.getType(), as) + ";\n");
			}
			return all.toString();
		}

		private final Map<String, String> given = new HashMap<>();

		private void bridge(IMethodBinding method, ITypeBinding base) {
			List<String> names = new ArrayList<>();
			String signature = signature(method, names);
			String text = result(method) + " " + type(base) + "." + methodName(method) + methodParameters(method, false) + signature + " {\n\t" + (type(method.getReturnType()).equals("void") ? "" : "return ") + methodName(method) + "("
					+ String.join(", ", names) + ");\n}\n";
			if (isProperty(method)) text = result(method) + " " + type(base) + "." + methodName(method) + " => " + methodName(method) + ";\n";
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
			names(node);
			returns = binding.getReturnType();
			IMethodBinding over = isStatic || type.isInterface() || Modifier.isPrivate(modifiers) ? null : isOfObject(binding) ? binding : overridden(binding);
			// .NET has a property that cannot be overridden.
			if (over != null && isException(type) && isObjectMethod(binding, "getCause", 0) && !isOurs(over.getDeclaringClass())) over = null;
			String kind;
			if (type.isInterface()) kind = isStatic ? "static " : "";
			else if (isStatic) kind = "static ";
			else if (Modifier.isPrivate(modifiers)) kind = "";
			else if (Modifier.isAbstract(modifiers)) kind = over != null ? "abstract override " : "abstract ";
			else if (over != null) kind = Modifier.isFinal(modifiers) ? "sealed override " : "override ";
			else kind = Modifier.isFinal(modifiers) || type.isAnonymous() || Modifier.isFinal(type.getModifiers()) && !type.isEnum() ? "" : "virtual ";
			int level = visibility.getOrDefault(root(binding), INTERNAL);
			if (Modifier.isPrivate(modifiers)) level = type.isNested() || isGeneric(type) || Arrays.stream(type.getDeclaredTypes()).anyMatch(Translator::isMoved) ? INTERNAL : PRIVATE;
			if (isOfObject(binding)) level = PUBLIC;
			List<String> declared = declared(node);
			String unpacked = unpack(node);
			String text = node.getBody() == null ? null : unpacked + statements(node.getBody().statements(), node.getBody());
			if (text != null && Modifier.isSynchronized(modifiers)) text = "lock (" + (isStatic ? "typeof(" + type(type.getErasure()) + ")" : "this") + ") {\n" + indent(text) + "}\n";
			String visible = type.isInterface() ? Modifier.isPrivate(modifiers) ? "private " : isStatic ? "public " : "" : shown(level, binding) + " ";
			if (isException(type) && isObjectMethod(binding, "getMessage", 0)) {
				scope.members.add(comment + "public override string Message {\n\tget {\n" + indent(indent(text)) + "\t}\n}\n");
				return;
			}
			// The published interface does not ask for this one, so that a class from outside need not have it.
			if (type.isInterface() && text == null && PUBLISHED.containsKey("D" + Translator.path(type.getTypeDeclaration()) + "#" + pascal(binding.getName()) + "/" + binding.getParameterTypes().length)) text = binding.getReturnType().getName().equals("void") ? "" : "throw new System.NotSupportedException();\n";
			if (isProperty(binding)) {
				scope.sink().add(comment + marks(node) + visible + kind + result(binding) + " " + methodName(binding) + (text == null ? " { get; }\n" : " {\n\tget {\n" + indent(indent(text)) + "\t}\n}\n"));
				method = null;
				return;
			}
			String head = comment + marks(node) + visible + kind + result(binding) + " " + methodName(binding) + methodParameters(binding, false) + "(" + String.join(", ", declared) + ")" + (over == null ? methodParameters(binding, true) : "");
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
				if (level == PRIVATE && (owner.isNested() || isGeneric(owner) || Arrays.stream(owner.getDeclaredTypes()).anyMatch(Translator::isMoved))) level = INTERNAL;
				boolean isStatic = Modifier.isStatic(modifiers), isFinal = Modifier.isFinal(modifiers);
				Object constant = isStatic && isFinal ? field.getConstantValue() : null;
				String value = initializer == null ? null : constant instanceof String s && !(initializer instanceof StringLiteral) ? literal(s) : converted(initializer, type);
				String text = comment + marks(node) + shown(level, field) + " ";
				boolean later = !isStatic && initializer != null && needsThis(initializer);
				if (initializer instanceof InfixExpression sum && overflows(sum)) value = "unchecked(" + value + ")";
				if (constant != null) text += "const ";
				else if (isStatic) text += isFinal ? "static readonly " : "static ";
				else if (isFinal && !later) text += "readonly ";
				if (Modifier.isVolatile(modifiers) && !type.getName().equals("long") && !type.getName().equals("double") && !TYPES.getOrDefault(qualified(type), "").endsWith("?")) text += "volatile ";
				text += type(type) + " " + identifier(fieldName(field));
				if (value != null && isStatic && constant == null && scope.inOrder) scope.forStatic.append(identifier(fieldName(field)) + " = " + value + ";\n");
				else if (later) scope.init.append(identifier(fieldName(field)) + " = " + value + ";\n");
				else if (value != null) text += " = " + value;
				scope.sink().add(text + ";\n");
				comment = "";
			}
		}

		private static boolean overflows(InfixExpression node) {
			if (node.getLeftOperand().resolveConstantExpressionValue() instanceof Long || node.getRightOperand().resolveConstantExpressionValue() instanceof Long) {
				if (!(node.getLeftOperand().resolveConstantExpressionValue() instanceof Number x) || !(node.getRightOperand().resolveConstantExpressionValue() instanceof Number y)) return false;
				var c = java.math.BigInteger.valueOf(x.longValue()); var d = java.math.BigInteger.valueOf(y.longValue());
				var e = node.getOperator() == InfixExpression.Operator.PLUS ? c.add(d) : node.getOperator() == InfixExpression.Operator.MINUS ? c.subtract(d) : node.getOperator() == InfixExpression.Operator.TIMES ? c.multiply(d) : java.math.BigInteger.ZERO;
				return e.bitLength() > 63;
			}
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
					String name = local(variable), type = type(variable.getType()), body = loop(s, s.getBody());
					if (isAssigned(variable, s.getBody())) {
						body = "{\n\t" + type + " " + name + " = " + name + "_each;\n" + body.substring(2);
						name += "_each";
					}
					yield "foreach (" + type + " " + name + " in " + expression(s.getExpression()) + ") " + body;
				}
				case ReturnStatement s -> s.getExpression() == null ? "return;\n" : "return " + sent(converted(s.getExpression(), returns), returns, returnsAs(s)) + ";\n";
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
			StringBuilder all = new StringBuilder("switch (" + (type.isEnum() ? atom(node.getExpression()) + ".Ordinal()" : expression(node.getExpression())) + ") {\n");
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
			if (from.isArray() && to.isArray() && from.getElementType().isTypeVariable() && !to.getElementType().isTypeVariable()) return "(" + type(to) + ")(object)" + atom(node);
			String target = isBoxed(to) ? TYPES.get(qualified(to)).replace("?", "") : to.getName();
			String own = from.isPrimitive() ? from.getName() : isBoxed(from) && node.resolveUnboxing() ? TYPES.get(qualified(from)).replace("?", "") : null;
			if (own != null && (to.isPrimitive() || isBoxed(to)) && !own.equals(target)) {
				Object constant = node.resolveConstantExpressionValue();
				if (own.equals("byte")) return target.equals("char") ? "unchecked((char)(sbyte)" + atom(node) + ")" : constant instanceof Byte b && b < 0 ? "unchecked((sbyte)" + atom(node) + ")" : "(sbyte)" + atom(node);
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
		private String returnsAs(ASTNode node) {
			for (ASTNode at = node; at != null; at = at.getParent()) {
				if (at instanceof LambdaExpression) return null;
				if (at instanceof MethodDeclaration method) return method.isConstructor() ? null : published(method.resolveBinding(), -1);
			}
			return null;
		}

		private boolean isEffect;

		private String effect(Expression node) {
			if (node instanceof ParenthesizedExpression in) return effect(in.getExpression());
			return (node instanceof MethodInvocation call && isProperty(call.resolveMethodBinding()) || node instanceof SuperMethodInvocation up && isProperty(up.resolveMethodBinding()) ? "_ = " : "") + effectOf(node);
		}

		private String effectOf(Expression node) {
			isEffect = node instanceof MethodInvocation || node instanceof SuperMethodInvocation;
			return plain(node);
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
					yield n.getOperator() + (isByte(n.getOperand()) ? n.getOperand().resolveConstantExpressionValue() instanceof Byte b && b < 0 ? "unchecked((sbyte)" + atom(n.getOperand()) + ")" : "(sbyte)" + atom(n.getOperand()) : expression(n.getOperand()));
				}
				case PostfixExpression n -> plain(n.getOperand()) + n.getOperator();
				case ConditionalExpression n -> conditional(n);
				case InstanceofExpression n -> {
					ITypeBinding type = n.getRightOperand().resolveBinding();
					if (qualified(type).equals("java.lang.RuntimeException")) yield "Sharpen.Throwables.IsRuntime(" + expression(n.getLeftOperand()) + ")";
					if (qualified(type).equals("java.lang.Error")) yield "Sharpen.Throwables.IsError(" + expression(n.getLeftOperand()) + ")";
					yield atom(n.getLeftOperand()) + " is " + type(type).replace("?", "");
				}
				case PatternInstanceofExpression n -> {
					IVariableBinding variable = ((TypePattern) n.getPattern()).getPatternVariable2().resolveBinding();
					String is = atom(n.getLeftOperand()) + " is " + type(variable.getType()).replace("?", "") + " " + local(variable);
					yield qualified(variable.getType()).equals("java.lang.RuntimeException") ? "(" + is + " && Sharpen.Throwables.IsRuntime(" + local(variable) + "))" : qualified(variable.getType()).equals("java.lang.Error") ? "(" + is + " && Sharpen.Throwables.IsError(" + local(variable) + "))" : is;
				}
				case CastExpression n -> cast(n);
				case ArrayAccess n -> atom(n.getArray()) + "[" + (isByte(n.getIndex()) ? "(sbyte)" : "") + expression(n.getIndex()) + "]";
				case ArrayCreation n -> array(n, n.getType().resolveBinding());
				case ArrayInitializer n -> "new " + type(n.resolveTypeBinding()) + elements(n);
				case ClassInstanceCreation n -> creation(n);
				case MethodInvocation n -> invocation(n);
				case SuperMethodInvocation n -> {
					boolean isAlone = isEffect;
					isEffect = false;
					String text = call(n.resolveMethodBinding(), "base", null, arguments(n.arguments(), n.resolveMethodBinding()));
					yield isAlone ? text : received(text, n.resolveMethodBinding().getReturnType(), published(n.resolveMethodBinding(), -1));
				}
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
				if (target == null && !declaring.isInterface() && !isGeneric(declaring))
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
			// Two literals are an int in C#, whatever Java makes of them.
			if (type.isPrimitive() && !isPrimitive(type, "int", "long", "float", "double", "boolean")) {
				if (isPrimitive(a, "int")) then = "(" + type(type) + ")" + then;
				if (isPrimitive(b, "int")) other = "(" + type(type) + ")" + other;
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
			boolean viaObject = to.isArray() && to.getElementType().isTypeVariable() || to.isTypeVariable() || from.isTypeVariable() || from.isCapture() || (isGeneric(to) || isGeneric(from)) && !from.isAssignmentCompatible(to);
			return "(" + type(to) + ")" + (viaObject ? "(object)" : "") + atom(value);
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
			boolean isOnce = hasEffect(left);
			String fromName = from.isPrimitive() ? from.getName() : TYPES.getOrDefault(qualified(from), "").replace("?", "");
			if (isShift) {
				if (own.equals("byte") && isOnce) throw unknown(node);
				if (own.equals("byte")) return target + " = unchecked((byte)((sbyte)" + target + " " + short1 + " " + value + "))";
				return target + " " + operator + " " + (fromName.equals("long") ? "(int)(" + value + ")" : value);
			}
			boolean isNarrow = List.of("byte", "short", "char").contains(own) && !fromName.equals(own) || own.equals("int") && List.of("long", "float", "double").contains(fromName) || own.equals("long") && List.of("float", "double").contains(fromName)
					|| own.equals("float") && fromName.equals("double");
			if (!isNarrow) return target + " " + operator + " " + value;
			if (isOnce) {
				// What is on the left must not run twice. For these operators only the lower bits of the value count.
				if (!"+=-=*=|=&=^=".contains(operator) || own.equals("float") || List.of("float", "double").contains(fromName)) throw unknown(node);
				return target + " " + operator + " unchecked((" + own + ")(" + value + "))";
			}
			return target + " = unchecked((" + own + ")(" + (own.equals("byte") && !"|=&=^=".contains(operator) ? "(sbyte)" : "") + target + " " + short1 + " (" + value + ")))";
		}

		private static boolean hasEffect(Expression node) {
			boolean[] found = {false};
			node.accept(new ASTVisitor() {
				@Override public boolean visit(MethodInvocation n) { return !(found[0] = true); }
				@Override public boolean visit(ClassInstanceCreation n) { return !(found[0] = true); }
				@Override public boolean visit(Assignment n) { return !(found[0] = true); }
				@Override public boolean visit(PostfixExpression n) { return !(found[0] = true); }
				@Override public boolean visit(PrefixExpression n) { return !(found[0] |= n.getOperator() == PrefixExpression.Operator.INCREMENT || n.getOperator() == PrefixExpression.Operator.DECREMENT); }
			});
			return found[0];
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
			if (all.size() == 2 && overflows(node)) return "unchecked(" + text + ")";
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
				String text = qualified(method.getDeclaringClass()).equals("java.lang.String") && isString(argument) ? expression(argument) : converted(argument, to);
				all.add(sent(text, to, published(method, i)));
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
			if (qualified(type).equals("java.lang.NullPointerException") && node.getParent() instanceof ThrowStatement) return all.isEmpty() ? "new System.ArgumentNullException()" : "new System.ArgumentNullException(null, " + all.getFirst() + ")";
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
				extra.add(published(published(constructor, i), type(one)) + " base" + i + "_");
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
			String text = "private sealed class " + name + parameters(generic) + bases(type) + constraints(generic) + " {\n" + indent(create) + body + "}\n";
			List<String> shared = own.shared;
			scope = own.parent;
			returns = savedReturns;
			method = savedMethod;
			scope.sink().add(text.replaceFirst("private sealed", "internal sealed"));
			scope.sink().addAll(shared);
			return "new " + name + parameters(generic) + "(" + String.join(", ", values) + ")";
		}

		private String invocation(MethodInvocation node) {
			boolean isAlone = isEffect;
			isEffect = false;
			String text = invoked(node);
			return isAlone ? text : received(text, node.resolveMethodBinding().getReturnType(), published(node.resolveMethodBinding(), -1));
		}

		private String invoked(MethodInvocation node) {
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
			String of = qualified(declaring), name = methodName(method), list = isProperty(method) ? "" : "(" + String.join(", ", arguments) + ")";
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
			if (Modifier.isDefault(method.getModifiers()) && seen != null && !seen.isInterface() && !seen.isTypeVariable() && !target(target)) return "((" + type(declaring) + ")" + object + ")." + name + generic(method) + list;
			return (target == null ? receiver : target + ".") + name + generic(method) + list;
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
			} else if (node instanceof ExpressionMethodReference e && (!(e.getExpression() instanceof Name n) || !(n.resolveBinding() instanceof ITypeBinding))) {
				body = call(method, e.getExpression() instanceof ThisExpression ? "this" : atom(e.getExpression()), e.getExpression().resolveTypeBinding(), passed(names, given, method, 0));
			} else {
				body = call(method, names.getFirst(), given[0].isCapture() || given[0].isTypeVariable() ? method.getDeclaringClass() : given[0], passed(names, given, method, 1));
			}
			if (!(node instanceof CreationReference)) body = received(body, method.getReturnType(), published(method, -1));
			return "(" + String.join(", ", names) + ") => " + body;
		}

		private List<String> passed(List<String> names, ITypeBinding[] given, IMethodBinding method, int from) {
			List<String> all = new ArrayList<>();
			for (int i = from; i < names.size(); i++) {
				ITypeBinding to = method.isVarargs() && i - from >= method.getParameterTypes().length - 1 ? null : method.getParameterTypes()[i - from];
				all.add(sent(names.get(i) + (to != null && to.isPrimitive() && isBoxed(given[i]) ? ".Value" : ""), to, published(method, i - from)));
			}
			return all;
		}
	}
}
