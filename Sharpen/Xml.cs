using System.Xml;
using Net = System.Collections.Generic;

namespace Sharpen;

// The simple API for XML of Java (SAX), over the reader of .NET: names as they stand in the file, no document type.
public class SAXException : System.Exception {
	public SAXException(string message) : base(message) { }
	public SAXException(string message, System.Exception cause) : base(message ?? cause?.Message, cause) { }
}
public class SAXParseException(XmlException cause) : SAXException((cause.Message.Contains("DTD", System.StringComparison.OrdinalIgnoreCase) ? "DOCTYPE is disallowed. " : "") + cause.Message, cause) {
	public int GetLineNumber() => cause.LineNumber;
	public int GetColumnNumber() => cause.LinePosition;
}
public class ParserConfigurationException(string message) : System.Exception(message) { }

public interface Attributes {
	int GetLength();
	string GetQName(int i);
	string GetValue(int i);
	string GetValue(string qName);
}
internal sealed class ReadAttributes(Net.List<(string Name, string Value)> all) : Attributes {
	public int GetLength() => all.Count;
	public string GetQName(int i) => i >= 0 && i < all.Count ? all[i].Name : null;
	public string GetValue(int i) => i >= 0 && i < all.Count ? all[i].Value : null;
	public string GetValue(string qName) => all.Find(a => a.Name == qName).Value;
}

public class DefaultHandler {
	public virtual void StartDocument() { }
	public virtual void EndDocument() { }
	public virtual void StartElement(string uri, string localName, string qName, Attributes attributes) { }
	public virtual void EndElement(string uri, string localName, string qName) { }
	public virtual void Characters(char[] ch, int start, int length) { }
}

public class InputSource(InputStream of) { public InputStream GetByteStream() => of; }

public class SAXParserFactory {
	private static readonly Net.HashSet<string> safe = new() { "http://xml.org/sax/features/external-general-entities", "http://xml.org/sax/features/external-parameter-entities" };
	public static SAXParserFactory NewInstance() => new();
	/// <summary>Only the safe values exist: no entities from outside, no document type.</summary>
	public virtual void SetFeature(string name, bool value) {
		if (value ? name != "http://apache.org/xml/features/disallow-doctype-decl" : !safe.Contains(name)) throw new ParserConfigurationException(name + "=" + value);
	}
	public virtual SAXParser NewSAXParser() => new();
}
public class SAXParser { public virtual XMLReader GetXMLReader() => new(); }

public class XMLReader {
	private DefaultHandler handler = new();
	public virtual void SetContentHandler(DefaultHandler h) => handler = h;
	public virtual void Parse(InputSource from) {
		using XmlReader xml = XmlReader.Create(new AsNet(from.GetByteStream(), null), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
		handler.StartDocument();
		while (Next(xml)) {
			switch (xml.NodeType) {
			case XmlNodeType.Element:
				Net.List<(string, string)> all = new();
				string name = xml.Name;
				bool empty = xml.IsEmptyElement;
				while (xml.MoveToNextAttribute()) all.Add((xml.Name, xml.Value));
				handler.StartElement("", "", name, new ReadAttributes(all));
				if (empty) handler.EndElement("", "", name);
				break;
			case XmlNodeType.EndElement:
				handler.EndElement("", "", xml.Name);
				break;
			case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
				char[] text = xml.Value.ToCharArray();
				handler.Characters(text, 0, text.Length);
				break;
			}
		}
		handler.EndDocument();
	}
	private static bool Next(XmlReader xml) {
		try {
			return xml.Read();
		} catch (XmlException e) {
			throw new SAXParseException(e);
		}
	}
}
