using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NovelForge.Runtime
{
    // Normalizes untyped object values across a save-file round-trip: Newtonsoft would otherwise
    // deserialize them as JObject/JArray/long, but the value model is double/bool/string/null plus
    // List<object> and Dictionary<string, object>.
    public class ScriptValueConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(object);

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            return ConvertToken(JToken.Load(reader));
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            switch (value)
            {
                case null:
                    writer.WriteNull();
                    return;
                case double d:
                    writer.WriteValue(d);
                    return;
                case string s:
                    writer.WriteValue(s);
                    return;
                case bool b:
                    writer.WriteValue(b);
                    return;
                case List<object> list:
                    writer.WriteStartArray();
                    foreach (object item in list)
                        serializer.Serialize(writer, item);
                    writer.WriteEndArray();
                    return;
                case Dictionary<string, object> map:
                    writer.WriteStartObject();
                    foreach (KeyValuePair<string, object> pair in map)
                    {
                        writer.WritePropertyName(pair.Key);
                        serializer.Serialize(writer, pair.Value);
                    }
                    writer.WriteEndObject();
                    return;
                default:
                    serializer.Serialize(writer, value);
                    return;
            }
        }

        private static object ConvertToken(JToken token)
        {
            switch (token.Type)
            {
                case JTokenType.Object:
                {
                    var map = new Dictionary<string, object>();
                    foreach (JProperty property in ((JObject)token).Properties())
                        map[property.Name] = ConvertToken(property.Value);
                    return map;
                }
                case JTokenType.Array:
                {
                    var list = new List<object>();
                    foreach (JToken item in (JArray)token)
                        list.Add(ConvertToken(item));
                    return list;
                }
                case JTokenType.Integer:
                case JTokenType.Float:
                    return ToDouble(((JValue)token).Value);
                case JTokenType.Boolean:
                case JTokenType.String:
                    return ((JValue)token).Value;
                case JTokenType.Null:
                case JTokenType.Undefined:
                    return null;
                default:
                    return ((JValue)token).Value;
            }
        }

        private static double ToDouble(object value)
        {
            switch (value)
            {
                case double d: return d;
                case float f: return (double)f;
                case decimal m: return (double)m;
                case long l: return l;
                case int i: return i;
                case ulong ul: return ul;
                case BigInteger big: return (double)big;
                default: return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
        }
    }
}
