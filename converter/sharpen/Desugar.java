package sharpen;

import java.io.IOException;
import java.nio.file.*;
import java.util.*;
import java.util.stream.Collectors;
import org.eclipse.jdt.core.JavaCore;
import org.eclipse.jdt.core.dom.*;

/**
 * Writes Java of today in the words of older Java, in place: records, multi-catch, switches with arrows and references to a method of an
 * object. The result is still Java, so a Java compiler can check it and tests can run on it.
 */
public final class Desugar {
	private record Change(int start, int length, String text) {}

	public static void main(String[] args) throws IOException {
		Path source = Path.of(args[0]);
		String[] classPath = Arrays.copyOfRange(args, 1, args.length);
		List<Path> files;
		try (var all = Files.walk(source)) {
			files = all.filter(f -> f.toString().endsWith(".java")).toList();
		}
		Map<String, Integer> counts = new TreeMap<>();
		// One change can be within another one, which then waits for the next round.
		for (int round = 0; round < 10; round++) {
			Map<Path, List<Change>> changes = new HashMap<>();
			ASTParser parser = ASTParser.newParser(AST.getJLSLatest());
			Map<String, String> options = JavaCore.getOptions();
			JavaCore.setComplianceOptions(JavaCore.VERSION_25, options);
			parser.setCompilerOptions(options);
			parser.setEnvironment(classPath, new String[] {source.toString()}, new String[] {"UTF-8"}, true);
			parser.setResolveBindings(true);
			String[] names = files.stream().map(Path::toString).toArray(String[]::new);
			String[] encodings = new String[names.length];
			Arrays.fill(encodings, "UTF-8");
			parser.createASTs(names, encodings, new String[0], new FileASTRequestor() {
				@Override
				public void acceptAST(String path, CompilationUnit unit) {
					try {
						String text = Files.readString(Path.of(path));
						Finder finder = new Finder(text, counts);
						unit.accept(finder);
						if (!finder.changes.isEmpty()) changes.put(Path.of(path), finder.changes);
					} catch (IOException e) {
						throw new java.io.UncheckedIOException(e);
					}
				}
			}, null);
			if (changes.isEmpty()) break;
			for (var file : changes.entrySet()) {
				StringBuilder text = new StringBuilder(Files.readString(file.getKey()));
				file.getValue().sort(Comparator.comparingInt(Change::start).reversed());
				for (Change change : file.getValue()) text.replace(change.start, change.start + change.length, change.text);
				Files.writeString(file.getKey(), text);
			}
		}
		System.out.println("Desugared " + counts);
	}

	private static final class Finder extends ASTVisitor {
		final List<Change> changes = new ArrayList<>();
		private final String text;
		private final Map<String, Integer> counts;

		Finder(String text, Map<String, Integer> counts) {
			this.text = text;
			this.counts = counts;
		}

		private String text(ASTNode node) {
			return text.substring(node.getStartPosition(), node.getStartPosition() + node.getLength());
		}

		private String texts(List<?> nodes, String separator) {
			return nodes.stream().map(n -> text((ASTNode) n)).collect(Collectors.joining(separator));
		}

		/** Returns false, so that nothing within the node is changed in the same round. */
		private boolean replace(String kind, ASTNode node, String by) {
			changes.add(new Change(node.getStartPosition(), node.getLength(), by));
			counts.merge(kind, 1, Integer::sum);
			return false;
		}

		/** Only Java's own serialization reads it. */
		@Override
		public boolean visit(FieldDeclaration node) {
			boolean isVersion = node.fragments().size() == 1 && ((VariableDeclarationFragment) node.fragments().getFirst()).getName().getIdentifier().equals("serialVersionUID");
			return !isVersion || replace("serialVersionUID", node, "");
		}

		@Override
		public boolean visit(CatchClause node) {
			if (!(node.getException().getType() instanceof UnionType union)) return true;
			String name = node.getException().getName().getIdentifier();
			String modifiers = node.getException().modifiers().isEmpty() ? "" : texts(node.getException().modifiers(), " ") + " ";
			StringBuilder all = new StringBuilder();
			for (Object type : union.types()) {
				if (!all.isEmpty()) all.append(" ");
				all.append("catch (" + modifiers + text((ASTNode) type) + " " + name + ") " + text(node.getBody()));
			}
			return replace("multi-catch", node, all.toString());
		}

		@Override
		public boolean visit(ExpressionMethodReference node) {
			Expression target = node.getExpression();
			if (target instanceof ThisExpression || target instanceof Name name && name.resolveBinding() instanceof ITypeBinding) return true;
			ITypeBinding type = node.resolveTypeBinding();
			if (type == null || type.getFunctionalInterfaceMethod() == null) return true;
			int count = type.getFunctionalInterfaceMethod().getParameterTypes().length;
			List<String> names = new ArrayList<>();
			for (int i = 0; i < count; i++) names.add("arg" + i);
			String list = "(" + String.join(", ", names) + ")";
			return replace("method of an object", node, list + " -> " + text(target) + "." + node.getName() + list);
		}

		@Override
		public boolean visit(TypeMethodReference node) {
			IMethodBinding method = node.resolveMethodBinding();
			ITypeBinding type = node.resolveTypeBinding();
			if (method == null || type == null || type.getFunctionalInterfaceMethod() == null) return true;
			List<String> names = new ArrayList<>();
			for (int i = 0; i < type.getFunctionalInterfaceMethod().getParameterTypes().length; i++) names.add("arg" + i);
			List<String> typed = new ArrayList<>(names);
			ITypeBinding[] types = type.getFunctionalInterfaceMethod().getParameterTypes();
			for (int i = 0; i < types.length; i++) typed.set(i, types[i].getQualifiedName() + " " + names.get(i));
			String all = "(" + String.join(", ", typed) + ")";
			String target = Modifier.isStatic(method.getModifiers()) ? text(node.getType()) : names.removeFirst();
			return replace("method of a generic type", node, all + " -> " + target + "." + node.getName() + "(" + String.join(", ", names) + ")");
		}

		@Override
		public boolean visit(ReturnStatement node) {
			if (!(node.getExpression() instanceof SwitchExpression expression)) return true;
			return replace("switch expression", node, plainSwitch(expression.getExpression(), expression.statements(), true));
		}

		@Override
		public boolean visit(SwitchStatement node) {
			boolean arrows = node.statements().stream().anyMatch(s -> s instanceof SwitchCase c && c.isSwitchLabeledRule());
			return !arrows || replace("switch with arrows", node, plainSwitch(node.getExpression(), node.statements(), false));
		}

		private String plainSwitch(Expression on, List<?> statements, boolean returns) {
			StringBuilder all = new StringBuilder("switch (" + text(on) + ") {\n");
			boolean hasDefault = false;
			for (Object statement : statements) {
				if (statement instanceof SwitchCase label) {
					hasDefault |= label.isDefault();
					if (label.isDefault()) all.append("default:\n");
					else for (Object value : label.expressions()) all.append("case " + text((ASTNode) value) + ":\n");
				} else if (statement instanceof YieldStatement yield && returns) {
					all.append("return " + text(yield.getExpression()) + ";\n");
				} else {
					String body = returns ? returned((ASTNode) statement) : text((ASTNode) statement);
					all.append(body + "\n");
					if (!ends((Statement) statement)) all.append("break;\n");
				}
			}
			if (returns && !hasDefault) all.append("default:\nthrow new IllegalStateException();\n");
			return all.append("}").toString();
		}

		/** The text with "return" for the "yield" of the switch around it; a switch inside keeps its own. */
		private String returned(ASTNode statement) {
			List<Integer> yields = new ArrayList<>();
			statement.accept(new ASTVisitor() {
				@Override
				public boolean visit(YieldStatement node) {
					yields.add(node.getStartPosition() - statement.getStartPosition());
					return true;
				}

				@Override
				public boolean visit(SwitchExpression node) {
					return false;
				}
			});
			StringBuilder all = new StringBuilder(text(statement));
			for (int at : yields.reversed()) all.replace(at, at + "yield".length(), "return");
			return all.toString();
		}

		private static boolean ends(Statement statement) {
			if (statement instanceof Block block) return !block.statements().isEmpty() && ends((Statement) block.statements().getLast());
			return statement instanceof ReturnStatement || statement instanceof YieldStatement yield && !yield.isImplicit() || statement instanceof ThrowStatement || statement instanceof ContinueStatement;
		}

		@Override
		public boolean visit(RecordDeclaration node) {
			String name = node.getName().getIdentifier();
			List<?> parts = node.recordComponents();
			Set<String> declared = new HashSet<>();
			String before = "";
			boolean hasConstructor = false;
			StringBuilder members = new StringBuilder();
			for (Object member : node.bodyDeclarations()) {
				if (member instanceof MethodDeclaration method) {
					if (method.isCompactConstructor()) {
						String body = text(method.getBody());
						before = body.substring(1, body.length() - 1);
						continue;
					}
					if (method.isConstructor() && method.parameters().size() == parts.size()) hasConstructor = true;
					declared.add(method.getName() + "/" + method.parameters().size());
				}
				members.append("\n" + text((ASTNode) member) + "\n");
			}
			StringBuilder all = new StringBuilder();
			if (node.getJavadoc() != null) all.append(text(node.getJavadoc()) + "\n");
			if (!node.modifiers().isEmpty()) all.append(texts(node.modifiers(), " ") + " ");
			boolean isMember = node.getParent() instanceof AbstractTypeDeclaration;
			if (isMember && !Modifier.isStatic(node.getModifiers())) all.append("static ");
			if (!Modifier.isFinal(node.getModifiers())) all.append("final ");
			all.append("class " + name + (node.typeParameters().isEmpty() ? "" : "<" + texts(node.typeParameters(), ", ") + ">"));
			if (!node.superInterfaceTypes().isEmpty()) all.append(" implements " + texts(node.superInterfaceTypes(), ", "));
			all.append(" {\n");
			StringBuilder parameters = new StringBuilder(), set = new StringBuilder(), same = new StringBuilder(), hash = new StringBuilder(), print = new StringBuilder();
			for (Object o : parts) {
				SingleVariableDeclaration part = (SingleVariableDeclaration) o;
				String type = text(part.getType()), id = part.getName().getIdentifier();
				all.append("private final " + type + " " + id + ";\n");
				parameters.append((parameters.isEmpty() ? "" : ", ") + type + " " + id);
				set.append("this." + id + " = " + id + ";\n");
				same.append(" && java.util.Objects.equals(" + id + ", other." + id + ")");
				hash.append((hash.isEmpty() ? "" : ", ") + id);
				print.append((print.isEmpty() ? "\"" : " + \", ") + id + "=\" + " + id);
				if (!declared.contains(id + "/0")) members.append("\n/** @return " + id + " */\npublic " + type + " " + id + "() {\nreturn " + id + ";\n}\n");
			}
			boolean isPublic = Modifier.isPublic(node.getModifiers()) || node.getParent() instanceof TypeDeclaration outer && outer.isInterface();
			String access = isPublic ? "public " : Modifier.isPrivate(node.getModifiers()) ? "private " : "";
			if (!hasConstructor) all.append("\n" + access + name + "(" + parameters + ") {\n" + before + "\n" + set + "}\n");
			if (!declared.contains("equals/1"))
				members.append("\n@Override\npublic boolean equals(Object o) {\nif (!(o instanceof " + name + ")) {\nreturn false;\n}\n" + name + " other = (" + name + ") o;\nreturn true" + same + ";\n}\n");
			if (!declared.contains("hashCode/0")) members.append("\n@Override\npublic int hashCode() {\nreturn java.util.Objects.hash(" + hash + ");\n}\n");
			if (!declared.contains("toString/0")) members.append("\n@Override\npublic String toString() {\nreturn \"" + name + "[\" + " + (print.isEmpty() ? "\"\"" : print) + " + \"]\";\n}\n");
			return replace("record", node, all.append(members).append("}").toString());
		}
	}
}
