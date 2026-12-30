using System.Linq;
using System.Text.Json;
using Protocol = NGit.Lfs.Protocol;

namespace Sharpen;

// JSON for the messages of Git LFS, instead of Google's Gson: without reflection, which a program that was trimmed or compiled ahead may not have.
public class JsonParseException(System.Exception cause) : RuntimeException(cause.Message, cause) { }

public class JsonReader(Reader of) : Closeable {
	internal string ReadAll() {
		StringBuilder all = new();
		char[] part = new char[4096];
		for (int n; (n = of.Read(part, 0, part.Length)) > 0;) all.Append(part, 0, n);
		return all.ToString();
	}
	public virtual void Close() => of.Close();
}

public sealed class FieldNamingPolicy { public static readonly FieldNamingPolicy LOWER_CASE_WITH_UNDERSCORES = new(); }
public class GsonBuilder {
	public GsonBuilder SetFieldNamingPolicy(FieldNamingPolicy policy) => this;
	public GsonBuilder DisableHtmlEscaping() => this;
	public Gson Create() => new();
}

public class Gson {
	private static readonly JsonWriterOptions plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	public string ToJson(object o) {
		Protocol.Request request = (Protocol.Request)o;
		using System.IO.MemoryStream to = new();
		using (Utf8JsonWriter json = new(to, plain)) {
			json.WriteStartObject();
			if (request.operation != null) json.WriteString("operation", request.operation);
			if (request.objects != null) {
				json.WriteStartArray("objects");
				foreach (Protocol.ObjectSpec one in request.objects) {
					json.WriteStartObject();
					if (one.oid != null) json.WriteString("oid", one.oid);
					json.WriteNumber("size", one.size);
					json.WriteEndObject();
				}
				json.WriteEndArray();
			}
			json.WriteEndObject();
		}
		return System.Text.Encoding.UTF8.GetString(to.ToArray());
	}

	public T FromJson<T>(JsonReader from, System.Type type) => FromJson<T>(from.ReadAll(), type);
	public T FromJson<T>(string from, System.Type type) {
		if (string.IsNullOrWhiteSpace(from)) return default;
		try {
			using JsonDocument json = JsonDocument.Parse(from);
			if (json.RootElement.ValueKind == JsonValueKind.Null) return default;
			return (T)(type == typeof(Protocol.Response) ? new Protocol.Response { objects = All(json.RootElement, "objects", ToObject) }
				: type == typeof(Protocol.ExpiringAction) ? (object)Fill(new Protocol.ExpiringAction { expiresAt = Text(json.RootElement, "expires_at"), expiresIn = Text(json.RootElement, "expires_in") }, json.RootElement)
				: throw new System.NotSupportedException(type.ToString()));
		} catch (System.Exception e) when (e is JsonException or System.InvalidOperationException or System.FormatException) {
			throw new JsonParseException(e);
		}
	}

	private static Protocol.ObjectInfo ToObject(JsonElement json) => new() {
		oid = Text(json, "oid"), size = Has(json, "size", out JsonElement size) ? size.GetInt64() : 0,
		actions = Has(json, "actions", out JsonElement actions) ? Pairs(actions, a => Fill(new Protocol.Action(), a)) : null,
		error = Has(json, "error", out JsonElement error) ? new() { code = Has(error, "code", out JsonElement code) ? code.GetInt32() : 0, message = Text(error, "message") } : null
	};
	private static A Fill<A>(A action, JsonElement json) where A : Protocol.Action {
		action.href = Text(json, "href");
		action.header = Has(json, "header", out JsonElement header) ? Pairs(header, h => Text(h)) : null;
		return action;
	}
	private static bool Has(JsonElement json, string name, out JsonElement value) => json.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;
	private static string Text(JsonElement json, string name) => Has(json, name, out JsonElement value) ? Text(value) : null;
	/// <summary>A number or a boolean is taken as text, too.</summary>
	private static string Text(JsonElement value) => value.ValueKind switch { JsonValueKind.String => value.GetString(), JsonValueKind.Null => null, JsonValueKind.Object or JsonValueKind.Array => throw new System.InvalidOperationException("Expected a string"), _ => value.GetRawText() };
	private static List<T> All<T>(JsonElement json, string name, System.Func<JsonElement, T> make) => Has(json, name, out JsonElement all) ? new ArrayList<T>(Arrays.AsList(all.EnumerateArray().Select(make).ToArray())) : null;
	private static Map<string, T> Pairs<T>(JsonElement json, System.Func<JsonElement, T> make) {
		LinkedHashMap<string, T> all = new();
		foreach (JsonProperty one in json.EnumerateObject()) all.Put(one.Name, make(one.Value));
		return all;
	}
}
