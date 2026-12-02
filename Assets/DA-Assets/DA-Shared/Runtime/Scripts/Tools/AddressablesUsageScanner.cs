#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;

namespace DA_Assets
{
    internal static class AddressablesUsageScanner
    {
        private const string DefaultObjectTypeName =
            "UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject";

        private const string EntryTypeName =
            "UnityEditor.AddressableAssets.Settings.AddressableAssetEntry";

        public static void Scan(
            HashSet<string> candidates,
            AssetUsageScanResult result)
        {
            Type defaultObjectType = FindType(DefaultObjectTypeName);
            if (defaultObjectType == null)
                return;

            try
            {
                if (!TryGetMemberValue(defaultObjectType, null, "Settings", out object settings))
                {
                    result.AddIssue(
                        "Addressables",
                        null,
                        $"Missing {DefaultObjectTypeName}.Settings.");
                    return;
                }

                if (settings == null)
                    return;

                Type entryType = FindType(EntryTypeName);
                if (entryType == null)
                {
                    result.AddIssue("Addressables", null, $"Missing {EntryTypeName}.");
                    return;
                }

                foreach (object entry in GetAllEntries(settings, entryType))
                {
                    ScanEntry(entry, candidates, result);
                }
            }
            catch (TargetInvocationException exception)
            {
                result.AddIssue(
                    "Addressables",
                    null,
                    exception.InnerException ?? exception);
            }
            catch (Exception exception)
            {
                result.AddIssue("Addressables", null, exception);
            }
        }

        private static IEnumerable<object> GetAllEntries(object settings, Type entryType)
        {
            Type listType = typeof(List<>).MakeGenericType(entryType);
            IList entries = (IList)Activator.CreateInstance(listType);

            MethodInfo getAllAssets = settings.GetType()
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.Name == "GetAllAssets")
                .Where(method =>
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    return parameters.Length > 0 &&
                           parameters[0].ParameterType.IsAssignableFrom(listType);
                })
                .OrderByDescending(method => method.GetParameters().Length)
                .FirstOrDefault();

            if (getAllAssets != null)
            {
                getAllAssets.Invoke(
                    settings,
                    BuildInvocationArguments(getAllAssets, entries));
                return entries.Cast<object>().ToArray();
            }

            if (!TryGetMemberValue(settings.GetType(), settings, "groups", out object groupsValue) ||
                groupsValue is not IEnumerable groups)
            {
                throw new MissingMemberException(settings.GetType().FullName, "GetAllAssets/groups");
            }

            foreach (object group in groups)
            {
                if (group == null)
                    continue;

                MethodInfo gatherAllAssets = group.GetType()
                    .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(method => method.Name == "GatherAllAssets")
                    .Where(method =>
                    {
                        ParameterInfo[] parameters = method.GetParameters();
                        return parameters.Length > 0 &&
                               parameters[0].ParameterType.IsAssignableFrom(listType);
                    })
                    .OrderByDescending(method => method.GetParameters().Length)
                    .FirstOrDefault();

                if (gatherAllAssets != null)
                {
                    gatherAllAssets.Invoke(
                        group,
                        BuildInvocationArguments(gatherAllAssets, entries));
                    continue;
                }

                if (TryGetMemberValue(group.GetType(), group, "entries", out object directEntries) &&
                    directEntries is IEnumerable enumerable)
                {
                    foreach (object entry in enumerable)
                    {
                        if (entry != null)
                            entries.Add(entry);
                    }
                }
            }

            return entries.Cast<object>().ToArray();
        }

        private static object[] BuildInvocationArguments(MethodInfo method, IList entries)
        {
            ParameterInfo[] parameters = method.GetParameters();
            object[] arguments = new object[parameters.Length];
            arguments[0] = entries;

            for (int i = 1; i < parameters.Length; i++)
            {
                Type parameterType = parameters[i].ParameterType;

                if (parameterType == typeof(bool))
                {
                    arguments[i] = true;
                }
                else if (parameters[i].HasDefaultValue)
                {
                    arguments[i] = parameters[i].DefaultValue;
                }
                else if (parameterType.IsValueType)
                {
                    arguments[i] = Activator.CreateInstance(parameterType);
                }
            }

            return arguments;
        }

        private static void ScanEntry(
            object entry,
            HashSet<string> candidates,
            AssetUsageScanResult result)
        {
            string entryPath = GetString(entry, "AssetPath")?.Replace('\\', '/');
            if (string.IsNullOrEmpty(entryPath))
                return;

            try
            {
                string entryGuid = GetString(entry, "guid");
                string address = GetString(entry, "address");
                object parentGroup = GetValue(entry, "parentGroup");
                string groupName = GetString(parentGroup, "Name");
                string[] labels = GetStrings(entry, "labels");
                string assetType = AssetDatabase.GetMainAssetTypeAtPath(entryPath)?.FullName;

                if (candidates.Contains(entryPath))
                {
                    result.AddReference(CreateReference(
                        entryPath,
                        entryPath,
                        entryGuid,
                        assetType,
                        AssetUsageKind.AddressableEntry,
                        groupName,
                        address,
                        labels));
                }

                foreach (string dependency in AssetDatabase.GetDependencies(entryPath, true))
                {
                    string dependencyPath = dependency.Replace('\\', '/');
                    if (string.Equals(dependencyPath, entryPath, StringComparison.OrdinalIgnoreCase) ||
                        !candidates.Contains(dependencyPath))
                    {
                        continue;
                    }

                    result.AddReference(CreateReference(
                        dependencyPath,
                        entryPath,
                        entryGuid,
                        assetType,
                        AssetUsageKind.AddressableDependency,
                        groupName,
                        address,
                        labels));
                }
            }
            catch (Exception exception)
            {
                result.AddIssue("Addressables", entryPath, exception);
            }
        }

        private static AssetUsageReference CreateReference(
            string candidatePath,
            string referrerPath,
            string referrerGuid,
            string referrerType,
            AssetUsageKind kind,
            string groupName,
            string address,
            string[] labels)
        {
            return new AssetUsageReference
            {
                CandidatePath = candidatePath,
                ReferrerPath = referrerPath,
                ReferrerGuid = referrerGuid,
                ReferrerType = referrerType,
                Kind = kind,
                AddressableGroup = groupName,
                AddressKey = address,
                AddressLabels = labels
            };
        }

        private static Type FindType(string fullName)
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(fullName, false))
                .FirstOrDefault(type => type != null);
        }

        private static object GetValue(object target, string memberName)
        {
            if (target == null)
                return null;

            return TryGetMemberValue(target.GetType(), target, memberName, out object value)
                ? value
                : null;
        }

        private static string GetString(object target, string memberName)
        {
            return GetValue(target, memberName)?.ToString();
        }

        private static string[] GetStrings(object target, string memberName)
        {
            object value = GetValue(target, memberName);
            if (value is string text)
                return new[] { text };

            return value is IEnumerable enumerable
                ? enumerable.Cast<object>()
                    .Where(item => item != null)
                    .Select(item => item.ToString())
                    .ToArray()
                : Array.Empty<string>();
        }

        private static bool TryGetMemberValue(
            Type type,
            object target,
            string memberName,
            out object value)
        {
            const BindingFlags flags =
                BindingFlags.Public |
                BindingFlags.NonPublic |
                BindingFlags.Instance |
                BindingFlags.Static;

            PropertyInfo property = type.GetProperty(memberName, flags);
            if (property != null)
            {
                value = property.GetValue(target);
                return true;
            }

            FieldInfo field = type.GetField(memberName, flags);
            if (field != null)
            {
                value = field.GetValue(target);
                return true;
            }

            value = null;
            return false;
        }
    }
}
#endif
