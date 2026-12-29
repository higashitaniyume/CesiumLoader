using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace FontMod
{
    /// <summary>Invoke Unity's Java bridge without referencing AndroidJNIModule at compile time.</summary>
    internal sealed class AndroidFontJava
    {
        private readonly Type _javaClass = Type.GetType("UnityEngine.AndroidJavaClass, UnityEngine.AndroidJNIModule");
        private readonly Type _javaObject = Type.GetType("UnityEngine.AndroidJavaObject, UnityEngine.AndroidJNIModule");
        private readonly Dictionary<string, MethodInfo> _generic = new Dictionary<string, MethodInfo>();
        private readonly Dictionary<string, MethodInfo> _void = new Dictionary<string, MethodInfo>();

        internal AndroidFontJava()
        {
            if (_javaClass == null || _javaObject == null)
                throw new InvalidOperationException("Unity AndroidJNIModule unavailable");

            foreach (MethodInfo method in _javaObject.GetMethods())
            {
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length == 0 || parameters[0].ParameterType != typeof(string)) continue;
                if (parameters.Length == 2 && parameters[1].ParameterType != typeof(object[])) continue;
                if (parameters.Length > 2) continue;
                if (method.IsGenericMethodDefinition)
                    _generic[method.Name] = method;
                else if (method.ReturnType == typeof(void))
                    _void[method.Name] = method;
            }
        }

        internal IDisposable Class(string name) =>
            (IDisposable)Activator.CreateInstance(_javaClass, new object[] { name });

        internal IDisposable New(string name, params object[] args) =>
            (IDisposable)Activator.CreateInstance(_javaObject, new object[] { name, args });

        internal T StaticField<T>(IDisposable target, string field) =>
            (T)_generic["GetStatic"].MakeGenericMethod(typeof(T)).Invoke(target, new object[] { field });

        internal IDisposable StaticObjectField(IDisposable target, string field) =>
            (IDisposable)_generic["GetStatic"].MakeGenericMethod(_javaObject).Invoke(target, new object[] { field });

        internal T Call<T>(IDisposable target, string method, params object[] args) =>
            (T)Invoke(target, "Call", method, typeof(T), args);

        internal IDisposable CallObject(IDisposable target, string method, params object[] args) =>
            (IDisposable)Invoke(target, "Call", method, _javaObject, args);

        internal T CallStatic<T>(IDisposable target, string method, params object[] args) =>
            (T)Invoke(target, "CallStatic", method, typeof(T), args);

        internal IDisposable CallStaticObject(IDisposable target, string method, params object[] args) =>
            (IDisposable)Invoke(target, "CallStatic", method, _javaObject, args);

        internal void CallVoid(IDisposable target, string method, params object[] args) =>
            _void["Call"].Invoke(target, new object[] { method, args });

        internal void CallStaticVoid(IDisposable target, string method, params object[] args) =>
            _void["CallStatic"].Invoke(target, new object[] { method, args });

        private object Invoke(IDisposable target, string kind, string method, Type type, object[] args)
        {
            return _generic[kind].MakeGenericMethod(type).Invoke(target, new object[] { method, args });
        }

        internal IDisposable NewDigest()
        {
            using (IDisposable type = Class("java.security.MessageDigest"))
                return CallStaticObject(type, "getInstance", "SHA-1");
        }

        internal string HashMetadata(string metadata)
        {
            return HashFontBytes(Encoding.UTF8.GetBytes(metadata)).Substring(0, 16);
        }

        internal string HashFontBytes(byte[] data)
        {
            try
            {
                // Metadata remains hashable even if this Unity build cannot marshal Java byte arrays.
                using (SHA1 digest = SHA1.Create())
                    return BitConverter.ToString(digest.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            }
            catch
            {
                return HashBytesInJava(data);
            }
        }

        private string HashBytesInJava(byte[] data)
        {
            using (IDisposable digest = NewDigest())
            {
                var chunk = new sbyte[Math.Min(65536, data.Length)];
                for (int offset = 0; offset < data.Length; offset += chunk.Length)
                {
                    int count = Math.Min(chunk.Length, data.Length - offset);
                    Buffer.BlockCopy(data, offset, chunk, 0, count);
                    CallVoid(digest, "update", chunk, 0, count);
                }
                return Hex(Call<sbyte[]>(digest, "digest"));
            }
        }

        internal static string Hex(sbyte[] bytes)
        {
            var result = new StringBuilder(bytes.Length * 2);
            foreach (sbyte value in bytes) result.Append(unchecked((byte)value).ToString("x2"));
            return result.ToString();
        }

        internal static string Error(Exception error) => error.GetBaseException().Message;
    }
}
