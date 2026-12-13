using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace PobOverlay
{
    /// <summary>JSON con lo que ya trae Windows, sin dependencias.</summary>
    static class Json
    {
        static JavaScriptSerializer New() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };
        public static string Write(object o) => New().Serialize(o);
        public static Node Read(string s) => new Node(New().DeserializeObject(s));
        public static T Read<T>(string s) => New().Deserialize<T>(s);
    }

    /// <summary>Lectura tolerante: lo que falta da vacío en vez de excepción.</summary>
    class Node : IEnumerable<Node>
    {
        readonly object v;
        public Node(object value) { v = value; }
        public Node this[string key] => new Node(v is Dictionary<string, object> d && d.TryGetValue(key, out var r) ? r : null);
        public bool Exists => v != null;
        public bool True => v is bool b && b;
        public string Text => v == null ? "" : System.Convert.ToString(v, CultureInfo.InvariantCulture);
        public double? Number => v == null || v is string || v is bool || v is IEnumerable ? (double?)null : System.Convert.ToDouble(v, CultureInfo.InvariantCulture);
        public int Int => (int)(Number ?? 0);
        public int Count => v is object[] a ? a.Length : 0;
        public IEnumerator<Node> GetEnumerator() { if (v is object[] a) foreach (var x in a) yield return new Node(x); }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
