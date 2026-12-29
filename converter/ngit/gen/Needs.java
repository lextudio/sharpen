package ngit.gen;

import java.io.IOException;
import java.nio.file.*;
import java.util.*;
import org.eclipse.jdt.core.JavaCore;
import org.eclipse.jdt.core.dom.*;

/** Lists what a source uses of the libraries: type, members, how often. */
public final class Needs {
	public static void main(String[] args) throws IOException {
		Map<String, Map<String, Integer>> all = new TreeMap<>();
		String[] names;
		try (var files = Files.walk(Path.of(args[0]))) {
			names = files.map(Path::toString).filter(f -> f.endsWith(".java")).toArray(String[]::new);
		}
		String[] encodings = new String[names.length];
		Arrays.fill(encodings, "UTF-8");
		ASTParser parser = ASTParser.newParser(AST.getJLSLatest());
		Map<String, String> options = JavaCore.getOptions();
		JavaCore.setComplianceOptions(JavaCore.VERSION_25, options);
		parser.setCompilerOptions(options);
		parser.setEnvironment(new String[] {args[1]}, new String[] {args[0]}, new String[] {"UTF-8"}, true);
		parser.setResolveBindings(true);
		parser.createASTs(names, encodings, new String[0], new FileASTRequestor() {
			@Override
			public void acceptAST(String path, CompilationUnit unit) {
				unit.accept(new ASTVisitor() {
					@Override
					public void preVisit(ASTNode node) {
						switch (node) {
							case MethodInvocation n -> add(n.resolveMethodBinding(), "");
							case SuperMethodInvocation n -> add(n.resolveMethodBinding(), "");
							case MethodReference n -> add(n.resolveMethodBinding(), "");
							case ClassInstanceCreation n -> add(n.resolveConstructorBinding(), n.getAnonymousClassDeclaration() != null ? "extended " : "");
							case SuperConstructorInvocation n -> add(n.resolveConstructorBinding(), "extended ");
							case Name n when n.resolveBinding() instanceof IVariableBinding v && v.isField() && v.getDeclaringClass() != null && !v.getDeclaringClass().isFromSource() -> put(v.getDeclaringClass(), "field " + v.getName() + " : " + v.getType().getName());
							case Type t when t.resolveBinding() != null && !t.resolveBinding().isFromSource() && !t.resolveBinding().isPrimitive() && !t.resolveBinding().isArray() && !t.resolveBinding().isTypeVariable() -> put(t.resolveBinding(), "");
							case MethodDeclaration n when n.resolveBinding() != null -> {
								IMethodBinding own = n.resolveBinding();
								for (ITypeBinding base = own.getDeclaringClass().getSuperclass(); base != null; base = base.getSuperclass())
									if (!base.isFromSource()) for (IMethodBinding m : base.getDeclaredMethods()) if (own.overrides(m)) add(m, "overridden ");
								for (ITypeBinding base : own.getDeclaringClass().getInterfaces()) if (!base.isFromSource()) for (IMethodBinding m : base.getDeclaredMethods()) if (own.overrides(m)) add(m, "implemented ");
							}
							default -> {}
						}
					}

					private void add(IMethodBinding method, String how) {
						if (method == null || method.getDeclaringClass().isFromSource()) return;
						IMethodBinding m = method.getMethodDeclaration();
						StringJoiner list = new StringJoiner(", ", "(", ")");
						for (ITypeBinding p : m.getParameterTypes()) list.add(p.getName());
						put(m.getDeclaringClass(), how + (Modifier.isStatic(m.getModifiers()) ? "static " : "") + (m.isConstructor() ? "new" : m.getName()) + list + (m.isConstructor() ? "" : " : " + m.getReturnType().getName()));
					}

					private void put(ITypeBinding type, String member) {
						String name = type.getErasure().getQualifiedName();
						if (name.isEmpty() || type.getErasure().isFromSource()) return;
						all.computeIfAbsent(name, _ -> new TreeMap<>()).merge(member, 1, Integer::sum);
					}
				});
			}
		}, null);
		for (var type : all.entrySet()) {
			System.out.println(type.getKey() + "\t" + type.getValue().values().stream().mapToInt(i -> i).sum());
			for (var member : type.getValue().entrySet()) if (!member.getKey().isEmpty()) System.out.println("\t" + member.getKey() + "\t" + member.getValue());
		}
	}
}
