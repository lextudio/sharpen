package sharpen;

import java.util.*;
import java.util.function.Function;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import org.eclipse.jdt.core.dom.*;

/**
 * A Javadoc comment as C#'s XML documentation, which editors show. The text is read from the source, as Javadoc is HTML that need not be
 * well formed; the syntax tree only says what its references mean.
 */
final class XmlDocs {
	/** @param references the C# name that a cref takes, by the text of the Java reference; null where there is none */
	record Member(List<String> parameters, List<String> typeParameters, boolean returns, boolean property, Function<String, String> references) {}

	private static final Pattern BLOCK_TAG = Pattern.compile("(?m)^\\s*@(\\w+)");
	private static final Pattern HTML = Pattern.compile("</?([a-zA-Z][a-zA-Z0-9]*)((?:\\s+[^<>\"']*(?:\"[^\"]*\"|'[^']*')?)*)\\s*/?>|&(#?\\w+);|[<>&]");
	private static final Pattern HREF = Pattern.compile("href\\s*=\\s*[\"']([^\"']*)[\"']");

	private final Member member;

	private XmlDocs(Member member) {
		this.member = member;
	}

	/** The lines of the documentation, each with "///", or "" if the comment says nothing that C# takes. */
	static String render(String comment, Member member) {
		// "/**/" counts as Javadoc and holds nothing.
		if (comment.length() < 5) return "";
		String text = comment.substring(3, comment.length() - 2).lines().map(l -> l.replaceFirst("^\\s*\\*(?!\\*) ?", "")).reduce("", (a, l) -> a + l.stripTrailing() + "\n");
		return new XmlDocs(member).document(text.strip());
	}

	private String document(String text) {
		if (text.matches("\\{@inheritDoc\\}")) return "/// <inheritdoc/>\n";
		List<String[]> tags = new ArrayList<>();
		Matcher at = BLOCK_TAG.matcher(text);
		int end = 0;
		String description = text, name = null;
		while (at.find()) {
			if (depth(text, at.start())) continue;
			if (name == null) description = text.substring(0, at.start());
			else tags.add(new String[] {name, text.substring(end, at.start()).strip()});
			name = at.group(1);
			end = at.end();
		}
		if (name != null) tags.add(new String[] {name, text.substring(end).strip()});

		StringBuilder all = new StringBuilder(), remarks = new StringBuilder();
		description = description.replace("{@inheritDoc}", "").strip();
		Matcher first = Pattern.compile("(?i)<(p|pre|ul|ol|h\\d|table|dl|div|blockquote)\\b").matcher(description);
		while (first.find()) {
			if (first.start() == 0) continue;
			remarks.append(description.substring(first.start()));
			description = description.substring(0, first.start());
			break;
		}
		// The documentation of a property often says only what its getter returns.
		if (description.isEmpty() && member.property()) {
			for (String[] tag : tags)
				if (tag[0].equals("return") && !tag[1].isBlank() && description.isEmpty()) description = Character.toUpperCase(tag[1].charAt(0)) + tag[1].substring(1);
		}
		if (!description.isEmpty()) element(all, "summary", "", description);

		List<String> seen = new ArrayList<>();
		for (String[] tag : tags) {
			String[] parts = tag[1].split("\\s+", 2);
			String rest = parts.length > 1 ? parts[1] : "";
			switch (tag[0]) {
				case "param" -> {
					boolean type = parts[0].startsWith("<");
					String parameter = type ? parts[0].replaceAll("[<>]", "") : parts[0];
					if (!member.property() && (type ? member.typeParameters() : member.parameters()).contains(parameter) && !seen.contains(parts[0]) && !rest.isBlank()) {
						element(all, type ? "typeparam" : "param", " name=\"" + parameter + "\"", rest);
						seen.add(parts[0]);
					}
				}
				case "return" -> {
					if ((member.returns() || member.property()) && !seen.contains("return") && !tag[1].isBlank()) element(all, member.property() ? "value" : "returns", "", tag[1]);
					seen.add("return");
				}
				case "throws", "exception" -> {
					String cref = member.references().apply(parts[0]);
					if (cref != null) element(all, "exception", " cref=\"" + escape(cref) + "\"", rest);
					else remarks.append("<p>Throws {@code " + parts[0] + "} " + rest);
				}
				case "see" -> {
					if (tag[1].startsWith("<a")) {
						Matcher href = HREF.matcher(tag[1]);
						if (href.find()) all.append("/// <seealso href=\"" + escape(href.group(1)) + "\"/>\n");
					} else if (!tag[1].startsWith("\"")) {
						String cref = member.references().apply(reference(tag[1])[0]);
						if (cref != null) all.append("/// <seealso cref=\"" + escape(cref) + "\"/>\n");
					}
				}
				case "deprecated" -> remarks.append("<p>Deprecated. " + tag[1]);
				default -> {}
			}
		}
		if (!remarks.isEmpty()) element(all, "remarks", "", remarks.toString());
		return all.toString();
	}

	/** Whether the place is within braces, as in code of a {@code} block. */
	private static boolean depth(String text, int at) {
		int depth = 0;
		for (int i = 0; i < at; i++) depth += text.charAt(i) == '{' ? 1 : text.charAt(i) == '}' && depth > 0 ? -1 : 0;
		return depth > 0;
	}

	private void element(StringBuilder all, String name, String attributes, String content) {
		String text = xml(content).replaceAll("<code>\\s*\n", "<code>\n").replaceAll("\n\\s*</code>", "\n</code>").strip();
		// One paragraph is no paragraph.
		if (text.startsWith("<para>") && text.endsWith("</para>") && text.indexOf("<para>", 1) < 0) text = text.substring("<para>".length(), text.length() - "</para>".length()).strip();
		if (text.isEmpty() && !name.equals("exception")) return;
		if (!text.contains("\n") && text.length() + name.length() < 100) {
			all.append("/// <" + name + attributes + ">" + text + "</" + name + ">\n");
			return;
		}
		all.append("/// <" + name + attributes + ">\n");
		text.lines().forEach(l -> all.append(l.isBlank() ? "///\n" : "/// " + l + "\n"));
		all.append("/// </" + name + ">\n");
	}

	/** Javadoc's mix of HTML and inline tags as well formed XML. */
	private String xml(String text) {
		StringBuilder all = new StringBuilder();
		Deque<String[]> open = new ArrayDeque<>();
		for (int from = 0; from < text.length(); ) {
			int brace = text.indexOf("{@", from);
			html(all, open, text.substring(from, brace < 0 ? text.length() : brace));
			if (brace < 0) break;
			int end = brace + 1;
			for (int depth = 1; depth > 0 && end < text.length(); end++) depth += text.charAt(end) == '{' ? 1 : text.charAt(end) == '}' ? -1 : 0;
			inline(all, open, text.substring(brace + 2, text.charAt(end - 1) == '}' ? end - 1 : end));
			from = end;
		}
		while (!open.isEmpty()) all.append(open.pop()[1]);
		return all.toString().replaceAll("(?m)[ \t]+$", "").replaceAll("\n{3,}", "\n\n");
	}

	private void inline(StringBuilder all, Deque<String[]> open, String tag) {
		String[] parts = tag.split("(?<=^\\w{1,20})\\s+", 2);
		String rest = parts.length > 1 ? parts[1] : "";
		boolean code = open.stream().anyMatch(e -> e[0].equals("pre") || e[0].equals("code"));
		switch (parts[0]) {
			case "code", "literal", "value" -> {
				if (rest.isEmpty()) return;
				all.append(code || parts[0].equals("literal") ? escape(rest) : "<c>" + escape(rest) + "</c>");
			}
			case "link", "linkplain" -> {
				String[] link = reference(rest);
				String cref = member.references().apply(link[0]);
				String label = link[1].isEmpty() ? link[0].replaceFirst("^#", "").replace('#', '.') : link[1];
				if (cref == null || code) all.append(code ? escape(label) : "<c>" + escape(label) + "</c>");
				else if (link[1].isEmpty()) all.append("<see cref=\"" + escape(cref) + "\"/>");
				else all.append("<see cref=\"" + escape(cref) + "\">" + escape(label) + "</see>");
			}
			default -> {}
		}
	}

	/** A reference and the label after it: the space between the types of parameters does not end it. */
	private static String[] reference(String text) {
		text = text.strip();
		int depth = 0, i = 0;
		for (; i < text.length(); i++) {
			char c = text.charAt(i);
			depth += c == '(' ? 1 : c == ')' ? -1 : 0;
			if (depth == 0 && Character.isWhitespace(c)) break;
		}
		return new String[] {text.substring(0, i), text.substring(i).strip().replaceAll("\\s+", " ")};
	}

	private void html(StringBuilder all, Deque<String[]> open, String text) {
		Matcher next = HTML.matcher(text);
		int from = 0;
		while (next.find()) {
			all.append(text, from, next.start());
			from = next.end();
			String found = next.group();
			if (next.group(3) != null) all.append(entity(next.group(3)));
			else if (next.group(1) == null) all.append(escape(found));
			else {
				String name = next.group(1).toLowerCase(Locale.ROOT);
				boolean closes = found.startsWith("</");
				switch (name) {
					case "p" -> {
						close(all, open, "p", false);
						if (!closes) push(all, open, "p", "<para>", "</para>");
					}
					case "pre" -> pair(all, open, closes, "pre", "<code>", "</code>");
					case "code", "tt" -> {
						if (open.stream().noneMatch(e -> e[0].equals("pre"))) pair(all, open, closes, "code", "<c>", "</c>");
					}
					case "ul", "ol" -> {
						if (!closes) close(all, open, "p", false);
						pair(all, open, closes, name, "<list type=\"" + (name.equals("ul") ? "bullet" : "number") + "\">", "</list>");
					}
					case "li" -> {
						close(all, open, "li", true);
						if (!closes && open.stream().anyMatch(e -> e[0].equals("ul") || e[0].equals("ol"))) push(all, open, "li", "<item><description>", "</description></item>");
					}
					case "a" -> {
						Matcher href = HREF.matcher(next.group(2));
						if (closes) close(all, open, "a", false);
						else if (href.find() && href.group(1).startsWith("http")) push(all, open, "a", "<see href=\"" + escape(href.group(1)) + "\">", "</see>");
					}
					case "br", "b", "i", "em", "strong", "u", "sup", "sub", "h1", "h2", "h3", "h4", "h5", "table", "tr", "td", "th", "thead", "tbody", "dl", "dt", "dd", "div", "span",
							"blockquote", "img", "hr", "var", "caption", "col", "colgroup" -> {}
					// What only looks like a tag, as a type argument.
					default -> all.append(escape(found));
				}
			}
		}
		all.append(text, from, text.length());
	}

	private static void pair(StringBuilder all, Deque<String[]> open, boolean closes, String name, String start, String end) {
		if (closes) close(all, open, name, false);
		else push(all, open, name, start, end);
	}

	private static void push(StringBuilder all, Deque<String[]> open, String name, String start, String end) {
		all.append(start);
		open.push(new String[] {name, end});
	}

	/** Closes the innermost element of the name and all within it; for an item, not beyond its list. */
	private static void close(StringBuilder all, Deque<String[]> open, String name, boolean item) {
		for (String[] one : open) {
			if (item && (one[0].equals("ul") || one[0].equals("ol"))) return;
			if (one[0].equals(name)) {
				String[] closed;
				do {
					closed = open.pop();
					all.append(closed[1]);
				} while (closed != one);
				return;
			}
		}
	}

	private static String entity(String name) {
		return switch (name) {
			case "lt", "gt", "amp", "quot", "apos" -> "&" + name + ";";
			case "nbsp" -> " ";
			case "mdash" -> "—";
			case "ndash" -> "–";
			case "hellip" -> "…";
			case "rarr" -> "→";
			default -> name.startsWith("#") ? "&" + name + ";" : "&amp;" + name + ";";
		};
	}

	private static String escape(String text) {
		return text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;");
	}
}
