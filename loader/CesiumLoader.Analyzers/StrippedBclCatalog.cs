using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;

namespace CesiumLoader.Analyzers
{
    /// <summary>
    /// Full catalog of <c>netstandard 2.0</c> types and members stripped by Astral Party 3.3.0
    /// CN (8vJXn6CN) ∪ INT (8vJXnINT) (Unity 2022.3.62f3 IL2CPP v31), ensuring CN ∩ INT dual-server safety.
    /// </summary>
    internal sealed class StrippedBclCatalog
    {
        private const string ResourceName = "CesiumLoader.Analyzers.Data.netstandard20-stripped-3.3.0.txt";

        private static readonly Lazy<StrippedBclCatalog> LazyInstance = new Lazy<StrippedBclCatalog>(LoadFromResource);

        private readonly HashSet<string> _strippedTypes;
        private readonly HashSet<string> _strippedMethods;
        private readonly HashSet<string> _strippedFields;

        private StrippedBclCatalog(
            HashSet<string> strippedTypes,
            HashSet<string> strippedMethods,
            HashSet<string> strippedFields)
        {
            _strippedTypes = strippedTypes;
            _strippedMethods = strippedMethods;
            _strippedFields = strippedFields;
        }

        public static StrippedBclCatalog Instance => LazyInstance.Value;

        public int StrippedTypeCount => _strippedTypes.Count;
        public int StrippedMethodCount => _strippedMethods.Count;
        public int StrippedFieldCount => _strippedFields.Count;

        private static StrippedBclCatalog LoadFromResource()
        {
            var types = new HashSet<string>(StringComparer.Ordinal);
            var methods = new HashSet<string>(StringComparer.Ordinal);
            var fields = new HashSet<string>(StringComparer.Ordinal);

            Assembly asm = typeof(StrippedBclCatalog).Assembly;
            using (Stream stream = asm.GetManifestResourceStream(ResourceName))
            {
                if (stream == null)
                    return new StrippedBclCatalog(types, methods, fields);

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Length < 3 || line[0] == '#') continue;
                        if (line[0] == 'T' && line[1] == '|')
                        {
                            types.Add(line.Substring(2));
                        }
                        else if (line[0] == 'M' && line[1] == '|')
                        {
                            methods.Add(line.Substring(2));
                        }
                        else if (line[0] == 'F' && line[1] == '|')
                        {
                            fields.Add(line.Substring(2));
                        }
                    }
                }
            }

            return new StrippedBclCatalog(types, methods, fields);
        }

        public static bool IsBclAssembly(IAssemblySymbol assembly)
        {
            if (assembly == null) return false;
            string name = assembly.Name;
            if (string.IsNullOrEmpty(name)) return false;

            if (string.Equals(name, "netstandard", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "mscorlib", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "System", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Microsoft.CSharp", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return name.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Microsoft.Win32.", StringComparison.OrdinalIgnoreCase);
        }

        public bool TryCheckStrippedType(ITypeSymbol type, out string fullTypeName, out string suggestion)
        {
            fullTypeName = null;
            suggestion = null;
            if (type == null) return false;

            INamedTypeSymbol named = UnwrapToNamedType(type);
            if (named == null || !IsBclAssembly(named.ContainingAssembly)) return false;

            string key = GetMetadataFullTypeName(named.OriginalDefinition);
            if (!_strippedTypes.Contains(key)) return false;

            fullTypeName = key;
            suggestion = GetSuggestionForType(key);
            return true;
        }

        public bool TryCheckStrippedMethod(IMethodSymbol method, out string displayTarget, out string suggestion)
        {
            displayTarget = null;
            suggestion = null;
            if (method == null) return false;

            IMethodSymbol orig = (method.ReducedFrom ?? method).OriginalDefinition;
            INamedTypeSymbol containingType = orig.ContainingType;
            if (containingType == null || !IsBclAssembly(containingType.ContainingAssembly)) return false;

            string typeKey = GetMetadataFullTypeName(containingType.OriginalDefinition);
            if (_strippedTypes.Contains(typeKey))
            {
                displayTarget = typeKey + "." + orig.Name;
                suggestion = GetSuggestionForType(typeKey);
                return true;
            }

            string methodKey = GetCanonicalMethodKey(orig);
            if (_strippedMethods.Contains(typeKey + "|" + methodKey))
            {
                displayTarget = typeKey + "." + methodKey;
                suggestion = GetSuggestionForMember(typeKey, orig.Name);
                return true;
            }

            return false;
        }

        public bool TryCheckStrippedField(IFieldSymbol field, out string displayTarget, out string suggestion)
        {
            displayTarget = null;
            suggestion = null;
            if (field == null) return false;

            INamedTypeSymbol containingType = field.ContainingType;
            if (containingType == null || !IsBclAssembly(containingType.ContainingAssembly)) return false;

            string typeKey = GetMetadataFullTypeName(containingType.OriginalDefinition);
            if (_strippedTypes.Contains(typeKey))
            {
                displayTarget = typeKey + "." + field.Name;
                suggestion = GetSuggestionForType(typeKey);
                return true;
            }

            if (_strippedFields.Contains(typeKey + "|" + field.Name))
            {
                displayTarget = typeKey + "." + field.Name;
                suggestion = GetSuggestionForMember(typeKey, field.Name);
                return true;
            }

            return false;
        }

        internal static string GetMetadataFullTypeName(INamedTypeSymbol type)
        {
            if (type == null) return string.Empty;
            INamedTypeSymbol orig = type.OriginalDefinition;
            if (orig.ContainingType != null)
                return GetMetadataFullTypeName(orig.ContainingType) + "+" + orig.MetadataName;

            INamespaceSymbol ns = orig.ContainingNamespace;
            if (ns == null || ns.IsGlobalNamespace)
                return orig.MetadataName;
            return ns.ToDisplayString() + "." + orig.MetadataName;
        }

        internal static string GetCanonicalMethodKey(IMethodSymbol originalMethod)
        {
            var sb = new StringBuilder(64);
            sb.Append(originalMethod.MetadataName);
            if (originalMethod.Arity > 0)
                sb.Append('`').Append(originalMethod.Arity);
            sb.Append('(');
            var parms = originalMethod.Parameters;
            for (int i = 0; i < parms.Length; i++)
            {
                if (i > 0) sb.Append(',');
                IParameterSymbol p = parms[i];
                sb.Append(GetCanonicalTypeSignature(p.Type));
                if (p.RefKind != RefKind.None)
                    sb.Append('&');
            }
            sb.Append(')');

            if (string.Equals(originalMethod.Name, "op_Implicit", StringComparison.Ordinal)
                || string.Equals(originalMethod.Name, "op_Explicit", StringComparison.Ordinal))
            {
                sb.Append("->").Append(GetCanonicalTypeSignature(originalMethod.ReturnType));
            }

            return sb.ToString();
        }

        internal static string GetCanonicalTypeSignature(ITypeSymbol type)
        {
            if (type == null) return "?";

            switch (type.TypeKind)
            {
                case TypeKind.Dynamic:
                    return "System.Object";

                case TypeKind.FunctionPointer:
                    return "fnptr";

                case TypeKind.TypeParameter:
                {
                    var tp = (ITypeParameterSymbol)type;
                    if (tp.TypeParameterKind == TypeParameterKind.Method)
                        return "!!" + tp.Ordinal;
                    return "!" + GetMetadataTypeParameterIndex(tp);
                }

                case TypeKind.Array:
                {
                    var arr = (IArrayTypeSymbol)type;
                    string elem = GetCanonicalTypeSignature(arr.ElementType);
                    return arr.Rank == 1
                        ? elem + "[]"
                        : elem + "[" + new string(',', arr.Rank - 1) + "]";
                }

                case TypeKind.Pointer:
                {
                    var ptr = (IPointerTypeSymbol)type;
                    return GetCanonicalTypeSignature(ptr.PointedAtType) + "*";
                }
            }

            if (type is INamedTypeSymbol named)
            {
                string defName = GetMetadataFullTypeName(named.OriginalDefinition);
                // Collect all type arguments across enclosing + nested generic types (ECMA-335 order)
                var allArgs = new List<ITypeSymbol>();
                CollectAllTypeArguments(named, allArgs);
                if (allArgs.Count == 0)
                    return defName;

                var sb = new StringBuilder(defName.Length + allArgs.Count * 16);
                sb.Append(defName).Append('<');
                for (int i = 0; i < allArgs.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(GetCanonicalTypeSignature(allArgs[i]));
                }
                sb.Append('>');
                return sb.ToString();
            }

            return type.ToDisplayString();
        }

        private static void CollectAllTypeArguments(INamedTypeSymbol named, List<ITypeSymbol> target)
        {
            if (named.ContainingType != null)
                CollectAllTypeArguments(named.ContainingType, target);

            var args = named.TypeArguments;
            for (int i = 0; i < args.Length; i++)
                target.Add(args[i]);
        }

        private static int GetMetadataTypeParameterIndex(ITypeParameterSymbol tp)
        {
            int offset = 0;
            INamedTypeSymbol cur = tp.DeclaringType?.ContainingType;
            while (cur != null)
            {
                offset += cur.TypeParameters.Length;
                cur = cur.ContainingType;
            }
            return offset + tp.Ordinal;
        }

        private static INamedTypeSymbol UnwrapToNamedType(ITypeSymbol type)
        {
            while (type != null)
            {
                if (type is INamedTypeSymbol named) return named;
                if (type is IArrayTypeSymbol arr) type = arr.ElementType;
                else if (type is IPointerTypeSymbol ptr) type = ptr.PointedAtType;
                else return null;
            }
            return null;
        }

        private static string GetSuggestionForType(string fullTypeName)
        {
            if (fullTypeName.StartsWith("System.Net.Http.", StringComparison.Ordinal)
                || string.Equals(fullTypeName, "System.Net.WebClient", StringComparison.Ordinal))
                return "游戏已裁剪 System.Net.Http 与 WebClient；HTTP/HTTPS 请求请改用 UnityEngine.Networking.UnityWebRequest";

            if (fullTypeName.StartsWith("System.IO.Compression.", StringComparison.Ordinal))
                return "游戏已裁剪 System.IO.Compression.ZipArchive/ZipFile；压缩流请改用 GZipStream/DeflateStream 或纯托管实现";

            if (fullTypeName.StartsWith("System.Reflection.Emit.", StringComparison.Ordinal))
                return "IL2CPP 无运行时 IL JIT，System.Reflection.Emit 已被整体裁剪；请改用静态委托或缓存反射";

            if (fullTypeName.StartsWith("System.Linq.", StringComparison.Ordinal))
                return "IQueryable/Queryable 已被裁剪；请改用 System.Linq.Enumerable（完整保留）";

            if (fullTypeName.StartsWith("System.Timers.", StringComparison.Ordinal))
                return "System.Timers 已被裁剪；请改用 DateTime.UtcNow 计时配合 ModBase.OnUpdate 或 CoroutineService";

            if (fullTypeName.StartsWith("System.Collections.Concurrent.", StringComparison.Ordinal))
                return "该并发集合类型已被裁剪；请改用 ConcurrentDictionary<K,V>（完整保留）或 lock + 标准集合";

            if (fullTypeName.StartsWith("System.IO.Pipes.", StringComparison.Ordinal)
                || fullTypeName.StartsWith("System.IO.MemoryMappedFiles.", StringComparison.Ordinal)
                || fullTypeName.StartsWith("System.IO.IsolatedStorage.", StringComparison.Ordinal))
                return "该 IO 命名空间已被整体裁剪；请改用 File.ReadAllText/WriteAllText 或本机回环 UDP/TCP Socket";

            if (fullTypeName.StartsWith("System.Runtime.Serialization.Json.", StringComparison.Ordinal))
                return "DataContractJsonSerializer 已被裁剪；跨服 JSON 请改用 CesiumLoader.SDK.Configuration.CesiumJson";

            if (fullTypeName.StartsWith("System.Diagnostics.Process", StringComparison.Ordinal)
                || string.Equals(fullTypeName, "Microsoft.Win32.SafeHandles.SafeProcessHandle", StringComparison.Ordinal))
                return "该进程类型在国际服已被整体裁剪且移动端不可用；打开外部链接请改用 UnityEngine.Application.OpenURL（详见 docs/api-reference/cn-vs-int-diff.md）";

            if (fullTypeName.StartsWith("System.Net.NetworkInformation.", StringComparison.Ordinal))
                return "该网络接口类型在国际服已被裁剪（详见 docs/api-reference/cn-vs-int-diff.md）";

            if (fullTypeName.StartsWith("System.Web.", StringComparison.Ordinal))
                return "System.Web 已被裁剪；URL 编解码请改用 Uri.EscapeDataString / Uri.UnescapeDataString";

            return "该 netstandard 2.0 类型在游戏（国服或国际服）AOT 构建中已被整体裁剪（详见 docs/api-reference/netstandard20-stripped.md 与 cn-vs-int-diff.md）";
        }

        private static string GetSuggestionForMember(string fullTypeName, string memberName)
        {
            if (string.Equals(fullTypeName, "System.Threading.Mutex", StringComparison.Ordinal))
                return "System.Threading.Mutex 全部公开成员均已被裁剪；线程同步请改用 lock";

            if (string.Equals(fullTypeName, "System.Version", StringComparison.Ordinal))
                return "System.Version 的 >= / <= 运算符在国际服已被裁剪；版本比较请改用 Version.CompareTo 或 SdkVersion.Compare";

            if (string.Equals(fullTypeName, "System.OperatingSystem", StringComparison.Ordinal))
                return "OperatingSystem.Version 在国际服已被裁剪（详见 docs/api-reference/cn-vs-int-diff.md）";

            if (string.Equals(fullTypeName, "System.DateTimeOffset", StringComparison.Ordinal))
                return "DateTimeOffset 多数运算与 Unix 时间戳方法已被裁剪；请改用 DateTime.UtcNow 与 Ticks 换算";

            if (string.Equals(fullTypeName, "System.Decimal", StringComparison.Ordinal))
                return "Decimal 部分解析/取整/强转重载已被裁剪；请优先改用 double/long 或其他已保留重载（详见 docs/api-reference/netstandard20-usable.md）";

            if (string.Equals(fullTypeName, "System.Reflection.Assembly", StringComparison.Ordinal))
                return "该 Assembly 反射成员已被 AOT 裁剪；请改用 RuntimeAssemblyService 或 docs/api-reference/netstandard20-usable.md 中已保留的成员";

            if (string.Equals(fullTypeName, "System.Collections.Concurrent.ConcurrentQueue`1", StringComparison.Ordinal))
                return "ConcurrentQueue<T> 的该成员已被裁剪（仅保留 Enqueue/TryDequeue/IsEmpty/Count 等）；请改用其他保留重载或 lock + Queue<T>";

            return "该 netstandard 2.0 成员重载在游戏（国服或国际服）AOT 构建中已被裁剪（详见 docs/api-reference/netstandard20-stripped.md 与 cn-vs-int-diff.md）";
        }
    }
}
