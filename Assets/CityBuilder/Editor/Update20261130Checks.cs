using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class Update20261130Checks
    {
        [Serializable] private sealed class Mapping { public string[] retainedStableIds; public MappingLabel[] labels; }
        [Serializable] private sealed class MappingLabel { public int index; public string label, pool; public MappingAsset[] assets; }
        [Serializable] private sealed class MappingAsset { public int number; public string name, sourceGuid; }

        [MenuItem("Tools/City Builder/Buildings/Apply V7 Mapping and Validate")]
        public static void ApplyMappingAndValidate()
        {
            BuildingCatalogGenerator.GenerateMissing();
            Run();
        }

        private static int assertions;
        private static void Check(bool value, string detail)
        {
            assertions++;
            if (!value) throw new InvalidOperationException("40-class update: " + detail);
        }

        [MenuItem("Tools/City Builder/Features/Validate V7 and 40 Classes")]
        public static void Run()
        {
            assertions = 0;
            Directory.CreateDirectory("Docs/Validation");
            JHYXNoARCoreBuildGuard.CheckConfiguration();
            var profile = CompanionProfile.Load();
            var labels = ClassifierPreprocess.Labels(File.ReadAllText("Assets/StreamingAssets/Classifier/labels.txt"));
            Check(profile.id == "jhyx40-v1" && profile.Matches(labels) && labels.Length == 40, "exact ordered labels/profile");
            Check(profile.InputRange == ClassifierInputRange.ZeroTo255 && profile.gridSize == 1, "RGB 0..255 single full frame");
            string[] expected = {
                "indoor-props", "utility", "vehicles", "sports", "indoor-props", "indoor-props", "indoor-props", "storefront",
                "gray-floor", "outdoor-props", "", "gray-floor", "gray-floor", "chairs", "utility", "indoor-props", "trees",
                "utility", "trees", "wood", "stone-path", "water", "utility", "plants", "utility", "stone-path", "stone",
                "stone-path", "stone", "utility", "plants", "plants", "flowers", "plants", "track", "outdoor-props", "utility",
                "utility", "indoor-props", ""
            };
            Check(profile.labels.Count(rule => !string.IsNullOrEmpty(rule.pool)) == 38 &&
                profile.labels.Where(rule => !string.IsNullOrEmpty(rule.pool)).Select(rule => rule.pool).Distinct().Count() == 16,
                "38 summonable labels, 16 trained pools, stairs reserved");
            var catalog = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            Check(catalog && catalog.Entries.Length == 116, "69 retained slots plus 47 new V7 variants");
            Check(catalog.Entries.Select(e => e.StableId).Distinct().Count() == catalog.Entries.Length, "stable IDs unique");
            var mapping = JsonUtility.FromJson<Mapping>(File.ReadAllText("Assets/CityBuilder/Editor/V7BuildingMapping.json"));
            Check(mapping.labels.Length == 40 && mapping.labels.Sum(row => row.assets.Length) == 83, "Excel mapping: 40 classes / 83 assets");
            Check(catalog.Entries.Skip(3).Take(mapping.retainedStableIds.Length).Select(e => e.StableId)
                .SequenceEqual(mapping.retainedStableIds), "all previous catalog slots and stable IDs retained");
            var bag = new EnvironmentBuildingPool(catalog, 42);
            var report = new List<string>();
            for (int i = 0; i < 40; i++)
            {
                var rule = profile.labels[i];
                var mapped = mapping.labels[i];
                Check(mapped.index == i && mapped.label == rule.label && mapped.pool == rule.pool, "Excel class identity " + rule.label);
                var eligible = catalog.Entries.Where(e => e.RecognitionLabels.Contains(rule.label)).ToArray();
                Check(eligible.Length == mapped.assets.Length && eligible.All(e => e.Prefab && e.BelongsToPool(rule.pool)) &&
                    eligible.Select(e => e.SourceGuid).OrderBy(guid => guid).SequenceEqual(mapped.assets.Select(a => a.sourceGuid).OrderBy(guid => guid)),
                    "exact Excel candidate set " + rule.label);
                foreach (var entry in eligible)
                {
                    var sourceMetadata = entry.Prefab.GetComponent<NormalizedBuilding>();
                    Check(sourceMetadata && sourceMetadata.SourceGuid == entry.SourceGuid && sourceMetadata.Ground.Length > 0 &&
                        entry.Prefab.GetComponent<BoxCollider>(), "every mapped wrapper resolves to its V7 source " + entry.StableId);
                }
                Check(rule.pool == expected[i], "document pool for " + rule.label);
                Check(JHYXMultiModelClassifier.GetBuildingPool(rule.label) == (expected[i] == "" ? "disabled" : expected[i]),
                    "public mapping API for " + rule.label);
                var scores = new float[40]; scores[i] = .8f;
                var history = new CompanionHistory();
                history.Add(new ClassifierSample(1, 1, 9.5, 9.6, scores, profileId: profile.id));
                var snapshot = history.Freeze(10, profile, true);
                var draws = bag.Draw(snapshot, 3);
                if (rule.pool == "")
                {
                    Check(snapshot.Pools.Count == 0 && draws.Count == 0, "disabled class never awards " + rule.label);
                    continue;
                }
                Check(snapshot.Labels.ContainsKey(rule.label) && snapshot.Pools.Count == 1, "frozen fine label retained " + rule.label);
                Check(draws.Count == 3 && draws.All(draw => catalog.Entries[draw.Definition].RecognitionLabels.Contains(rule.label)),
                    "actual pool draw uses fine-label prefab " + rule.label);
                foreach (var draw in draws)
                {
                    var entry = catalog.Entries[draw.Definition];
                    var metadata = entry.Prefab.GetComponent<NormalizedBuilding>();
                    Check(metadata && metadata.Ground.Length > 0 && entry.Prefab.GetComponent<BoxCollider>(), "wrapper metadata/collider");
                    var rs = entry.Prefab.GetComponentsInChildren<Renderer>(true);
                    Check(rs.Length > 0 && rs.All(r => r.sharedMaterials.All(m => m && m.shader && !m.shader.name.Contains("Error"))), "materials/shaders intact");
                    var bounds = rs[0].bounds;
                    foreach (var r in rs) bounds.Encapsulate(r.bounds);
                    Check(bounds.size.x <= 1.025f && bounds.size.y <= 1.025f && bounds.size.z <= 1.025f && Mathf.Abs(bounds.min.y) < .001f,
                        "one-cell size and bottom pivot " + rule.label);
                }
                report.Add(i + " " + rule.label + " -> " + CompanionProfile.PoolName(rule.pool) + " -> " + draws[0].StableId +
                    "; candidates=" + string.Join("; ", mapped.assets.Select(a => a.number + " " + a.name)));
                Check(history.Freeze(12, profile, true).Samples == 0 && history.Freeze(10, profile, false).Samples == 0,
                    "stale or unavailable input never awards");
            }
            Check(catalog.Entries.Any(e => e.BelongsToPool("stairs") && e.Prefab && e.RecognitionLabels.Length == 0), "reserved stair module");
            var low = new CompanionHistory(); var lowScores = Enumerable.Repeat(.025f, 40).ToArray();
            low.Add(new ClassifierSample(1, 1, 9.5, 9.6, lowScores, profileId: profile.id));
            Check(low.Freeze(10, profile, true).Pools.Count == 0, "low-score candidates are never filled in");
            var cross = new CompanionHistory(); var one = new float[40]; one[7] = .9f;
            cross.Add(new ClassifierSample(1, 1, 9.5, 9.6, one, profileId: "old-profile"));
            Check(cross.Freeze(10, profile, true).Samples == 0, "foreign profile cannot contaminate snapshot");
            var logits = new[] { -2f, 10f, 0f }; ElementClassifierModel.NormalizeScores(logits);
            Check(logits.All(x => x >= 0 && x <= 1) && Mathf.Abs(logits.Sum() - 1) < .0001f && logits[1] > .99f, "logit normalization");
            using (var model = new ElementClassifierModel(File.ReadAllBytes("Assets/StreamingAssets/Classifier/model_unquant.tflite"),
                File.ReadAllText("Assets/StreamingAssets/Classifier/labels.txt"), 2, profile.InputRange))
            {
                var frame = new ClassifierFrame { Rgba = new byte[] { 60, 140, 80, 255 }, Width = 1, Height = 1 };
                ClassifierPreprocess.Fill(frame, model.Width, model.Height, model.Input, null, 1, 0, 0, model.InputRange);
                double start = Time.realtimeSinceStartupAsDouble; model.Invoke();
                Check(model.Scores.Length == 40 && model.Scores.All(s => s >= 0 && s <= 1) && Mathf.Abs(model.Scores.Sum() - 1) < .01f,
                    "real native 40-output inference");
                report.Add("Native 40-class CPU inference ms: " + ((Time.realtimeSinceStartupAsDouble - start) * 1000).ToString("F1"));
                report.Add(model.TensorDescription);
            }
            CitySnapshotChecks.Run();
            report.Insert(0, "PASS " + assertions + " assertions; synthetic frames, no physical camera/GPS/device.");
            File.WriteAllLines("Docs/Validation/V7BuildingMapping-Checks.txt", report);
            Debug.Log("[Update20261130Checks] " + report[0]);
        }

        public static void ValidateAndPlay()
        {
            BuildingCatalogGenerator.Generate();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/EasyAR_CityBuilder.unity", OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().First(o => o.GetComponent<CityRecognitionController>());
            var service = root.GetComponent<CityRecognitionController>().Classifier;
            Check(service && root.GetComponent<JHYXMultiModelClassifier>() && root.GetComponent<ARWeatherHUD>() && root.GetComponent<ARWeatherVFX>(), "scene wiring");
            service.ConfigureProfile(CompanionProfile.Load());
            var hud = new SerializedObject(root.GetComponent<JHYXFeatureOverlay>());
            hud.FindProperty("showHud").boolValue = true; hud.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Run();
            CityRecognitionChecks.RunCurrentClassifierChecks();
            IndependentFeatures.Editor.IndependentFeaturesChecks.Run();
            CityRecognitionChecks.CompileAndroid();
            File.WriteAllText("Docs/Validation/Update20261130-Compile.txt", "PASS: Unity Editor and Android Player scripts compiled; ARCore guard passed. No APK/IL2CPP/device test.\n");
            RecognitionPlaySmoke.Start();
        }
    }
}
