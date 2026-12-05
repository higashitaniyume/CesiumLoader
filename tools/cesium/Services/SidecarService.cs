using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CesiumLoader.SDK.Manifests;

namespace Apcsm.Services
{
    internal sealed class ModSidecar
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "1.0.0";
        public string Author { get; set; } = "";
        public string Description { get; set; } = "";
        public int Permissions { get; set; }
        public string SdkVersion { get; set; } = "";
        public List<string> Platforms { get; set; } = new();
        public List<(string Id, string MinVersion)> Dependencies { get; set; } = new();
        public bool? Enabled { get; set; }
    }

    internal static class SidecarService
    {
        public static ModSidecar ParseJson(string json)
        {
            var m = new ModSidecar();
            if (string.IsNullOrWhiteSpace(json)) return m;
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return m;

            m.Id = GetStr(root, "id") ?? GetStr(root, "name") ?? "";
            m.Name = GetStr(root, "name") ?? m.Id;
            m.Version = GetStr(root, "version") ?? "1.0.0";
            m.Author = GetStr(root, "author") ?? "";
            m.Description = GetStr(root, "description") ?? "";
            m.SdkVersion = GetStr(root, "sdkVersion") ?? "";
            if (root.TryGetProperty("permissions", out var perm) && perm.ValueKind == JsonValueKind.Number)
                m.Permissions = perm.GetInt32();
            if (root.TryGetProperty("enabled", out var en) && (en.ValueKind == JsonValueKind.True || en.ValueKind == JsonValueKind.False))
                m.Enabled = en.GetBoolean();

            if (root.TryGetProperty("platforms", out var plats) && plats.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in plats.EnumerateArray())
                {
                    if (p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                        m.Platforms.Add(p.GetString());
                }
            }

            if (root.TryGetProperty("dependencies", out var deps) && deps.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in deps.EnumerateArray())
                {
                    if (d.ValueKind != JsonValueKind.Object) continue;
                    string depId = GetStr(d, "id");
                    if (string.IsNullOrEmpty(depId)) continue;
                    string minVer = GetStr(d, "minVersion");
                    m.Dependencies.Add((depId, string.IsNullOrEmpty(minVer) ? null : minVer));
                }
            }
            return m;
        }

        public static string SerializeJson(ModSidecar m)
        {
            using var ms = new MemoryStream();
            using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions
            {
                Indented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }))
            {
                writer.WriteStartObject();
                writer.WriteString("id", m.Id ?? "");
                writer.WriteString("name", string.IsNullOrEmpty(m.Name) ? (m.Id ?? "") : m.Name);
                writer.WriteString("version", string.IsNullOrEmpty(m.Version) ? "1.0.0" : m.Version);
                writer.WriteString("author", m.Author ?? "");
                writer.WriteString("description", m.Description ?? "");
                writer.WriteNumber("permissions", m.Permissions);
                writer.WriteString("sdkVersion", m.SdkVersion ?? "");

                if (m.Platforms != null && m.Platforms.Count > 0)
                {
                    writer.WriteStartArray("platforms");
                    foreach (string p in m.Platforms) writer.WriteStringValue(p);
                    writer.WriteEndArray();
                }

                writer.WriteStartArray("dependencies");
                if (m.Dependencies != null)
                {
                    foreach (var (id, minVer) in m.Dependencies)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("id", id ?? "");
                        writer.WriteString("minVersion", minVer ?? "");
                        writer.WriteEndObject();
                    }
                }
                writer.WriteEndArray();

                if (m.Enabled.HasValue)
                    writer.WriteBoolean("enabled", m.Enabled.Value);

                writer.WriteEndObject();
            }

            return Encoding.UTF8.GetString(ms.ToArray());
        }

        /// <summary>
        /// 使用 System.Reflection.Metadata 从已编译 DLL 中读取 [ModManifest] 特性（不执行任何游戏/模组代码）。
        /// 优先读取程序集级 [assembly: ModManifest(...)]，否则查找类级 [ModManifest(...)]。
        /// </summary>
        public static ModSidecar ReadManifestFromDll(string dllPath)
        {
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath)) return null;

            using var stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return null;

            var reader = pe.GetMetadataReader();
            string assemblyName = reader.GetString(reader.GetAssemblyDefinition().Name);

            CustomAttribute? found = null;

            // 1. Assembly-level [assembly: ModManifest(...)]
            foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
            {
                var attr = reader.GetCustomAttribute(handle);
                if (IsModManifestAttribute(reader, attr))
                {
                    found = attr;
                    break;
                }
            }

            // 2. Fallback: Type-level [ModManifest(...)] on ModEntry or any type
            if (!found.HasValue)
            {
                foreach (var typeHandle in reader.TypeDefinitions)
                {
                    var td = reader.GetTypeDefinition(typeHandle);
                    foreach (var attrHandle in td.GetCustomAttributes())
                    {
                        var attr = reader.GetCustomAttribute(attrHandle);
                        if (IsModManifestAttribute(reader, attr))
                        {
                            found = attr;
                            break;
                        }
                    }
                    if (found.HasValue) break;
                }
            }

            if (!found.HasValue) return null;

            var decoded = found.Value.DecodeValue(SimpleAttributeTypeProvider.Instance);
            var sidecar = new ModSidecar
            {
                Id = assemblyName,
                Name = assemblyName,
                Version = "1.0.0"
            };

            if (decoded.FixedArguments.Length > 0 && decoded.FixedArguments[0].Value is string name && !string.IsNullOrEmpty(name))
                sidecar.Name = name;
            if (decoded.FixedArguments.Length > 1 && decoded.FixedArguments[1].Value is string ver && !string.IsNullOrEmpty(ver))
                sidecar.Version = ver;
            if (decoded.FixedArguments.Length > 2 && decoded.FixedArguments[2].Value is string author)
                sidecar.Author = author ?? "";
            if (decoded.FixedArguments.Length > 3 && decoded.FixedArguments[3].Value is string desc)
                sidecar.Description = desc ?? "";

            foreach (var named in decoded.NamedArguments)
            {
                switch (named.Name)
                {
                    case "Permissions":
                        if (named.Value != null) sidecar.Permissions = Convert.ToInt32(named.Value);
                        break;
                    case "SdkVersion":
                        sidecar.SdkVersion = named.Value as string ?? "";
                        break;
                    case "Platforms":
                        if (named.Value != null)
                        {
                            int bits = Convert.ToInt32(named.Value);
                            sidecar.Platforms = ModPlatforms.ToNames((ModPlatform)bits).ToList();
                        }
                        break;
                }
            }

            return sidecar;
        }

        private static bool IsModManifestAttribute(MetadataReader reader, CustomAttribute attr)
        {
            string fullName = null;
            if (attr.Constructor.Kind == HandleKind.MemberReference)
            {
                var mr = reader.GetMemberReference((MemberReferenceHandle)attr.Constructor);
                if (mr.Parent.Kind == HandleKind.TypeReference)
                {
                    var tr = reader.GetTypeReference((TypeReferenceHandle)mr.Parent);
                    fullName = reader.GetString(tr.Namespace) + "." + reader.GetString(tr.Name);
                }
            }
            else if (attr.Constructor.Kind == HandleKind.MethodDefinition)
            {
                var md = reader.GetMethodDefinition((MethodDefinitionHandle)attr.Constructor);
                var td = reader.GetTypeDefinition(md.GetDeclaringType());
                fullName = reader.GetString(td.Namespace) + "." + reader.GetString(td.Name);
            }
            return string.Equals(fullName, "CesiumLoader.SDK.Manifests.ModManifestAttribute", StringComparison.Ordinal);
        }

        private static string GetStr(JsonElement obj, string key)
        {
            if (obj.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.String)
                return val.GetString();
            return null;
        }

        public static int CompareVersion(string a, string b)
        {
            int[] pa = ParseVersion(a);
            int[] pb = ParseVersion(b);
            for (int i = 0; i < 3; i++)
                if (pa[i] != pb[i]) return pa[i] > pb[i] ? 1 : -1;
            return 0;
        }

        public static int[] ParseVersion(string v)
        {
            var r = new int[3];
            if (string.IsNullOrEmpty(v)) return r;
            int dash = v.IndexOf('-');
            if (dash >= 0) v = v.Substring(0, dash);
            string[] parts = v.Split('.');
            for (int i = 0; i < 3 && i < parts.Length; i++)
            {
                if (int.TryParse(parts[i], out int n)) r[i] = n;
            }
            return r;
        }

        public static bool IsSameCoreMetadata(ModSidecar a, ModSidecar b)
        {
            if (a == null || b == null) return false;
            return string.Equals(a.Id, b.Id, StringComparison.Ordinal)
                && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
                && string.Equals(a.Version, b.Version, StringComparison.Ordinal)
                && string.Equals(a.Author, b.Author, StringComparison.Ordinal)
                && string.Equals(a.Description, b.Description, StringComparison.Ordinal)
                && a.Permissions == b.Permissions
                && string.Equals(a.SdkVersion ?? "", b.SdkVersion ?? "", StringComparison.Ordinal)
                && (a.Platforms ?? new List<string>()).SequenceEqual(b.Platforms ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        }

        private sealed class SimpleAttributeTypeProvider : ICustomAttributeTypeProvider<string>
        {
            public static readonly SimpleAttributeTypeProvider Instance = new();
            public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
            public string GetSystemType() => "System.Type";
            public string GetSZArrayType(string elementType) => elementType + "[]";
            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
            {
                var td = reader.GetTypeDefinition(handle);
                return reader.GetString(td.Namespace) + "." + reader.GetString(td.Name);
            }
            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            {
                var tr = reader.GetTypeReference(handle);
                return reader.GetString(tr.Namespace) + "." + reader.GetString(tr.Name);
            }
            public string GetTypeFromSerializedName(string name) => name;
            public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
            public bool IsSystemType(string type) => type == "System.Type";
        }
    }
}
