using DA_Assets.Constants;
using DA_Assets.DAI;
using DA_Assets.Shared.Extensions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace DA_Assets.Tools
{
    internal class SpriteRemoverWindow : EditorWindow
    {
        public const string RemoveUnusedSprites = "Remove unused sprites";

        [SerializeField] private DAInspectorUITK _uitk;
        [SerializeField] private string spritesPath = Path.Combine("Assets", "Sprites");

        private static readonly string[] HelpSteps =
        {
            "Choose a folder inside Assets that contains sprite assets.",
            "Save or close every dirty and untitled scene before scanning.",
            "Scan project checks all saved assets, not only the active scene.",
            "Closed scenes, prefabs and Addressables entries are included.",
            "Unused sprites are selected automatically.",
            "Dynamic-risk sprites stay unchecked until you select them manually.",
            "Filters change only the visible rows and do not change selection.",
            "Move to Trash revalidates the selection before moving asset files."
        };

        private readonly List<SpriteRemovalCandidate> _candidates =
            new List<SpriteRemovalCandidate>();

        private readonly List<SpriteRemovalCandidate> _visibleCandidates =
            new List<SpriteRemovalCandidate>();

        private TextField _pathField;
        private Toggle _showUnusedToggle;
        private Toggle _showDynamicToggle;
        private Label _summaryLabel;
        private Label _statusLabel;
        private ListView _listView;
        private CustomButton _scanButton;
        private CustomButton _moveButton;
        private VisualElement _helpPanel;
        private Button _helpButton;
        private AssetUsageScanResult _scanResult;

        [MenuItem("Tools/" + DAConstants.Publisher + "/" + nameof(DA_Assets.Tools) + ": " + RemoveUnusedSprites, false, 90)]
        public static void ShowWindow()
        {
            SpriteRemoverWindow wnd = GetWindow<SpriteRemoverWindow>(RemoveUnusedSprites);
            wnd.minSize = DAI_UitkConstants.SpriteRemoverSize;
            wnd.maxSize = new Vector2(2000, 2000);
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            if (_uitk == null)
            {
                root.Add(new Label("DAInspectorUITK is not assigned.")
                {
                    name = "sprite-remover-missing-uitk"
                });
                return;
            }

            VisualElement shell = new VisualElement
            {
                name = "sprite-remover-root",
                style =
                {
                    flexDirection = FlexDirection.Column,
                    flexGrow = 1,
                    backgroundColor = _uitk.ColorScheme.BG
                }
            };
            UIHelpers.SetDefaultPadding(shell);
            root.Add(shell);

            VisualElement topArea = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexGrow = 1,
                    minHeight = 0
                }
            };
            shell.Add(topArea);

            var sharedLocalizator =
                DA_Assets.Shared.SharedConfig.Instance.Localizator.Init();
            _helpPanel = _uitk.BuildHelpPanel(
                sharedLocalizator.Language,
                HelpSteps);
            _helpPanel.name = "sprite-remover-help-panel";
            topArea.Add(_helpPanel);

            VisualElement contentColumn = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Column,
                    flexGrow = 1,
                    minWidth = 0,
                    minHeight = 0
                }
            };
            topArea.Add(contentColumn);

            VisualElement sourcePanel = _uitk.CreateSectionPanel(withBorder: true);
            sourcePanel.name = "sprite-remover-source-panel";
            sourcePanel.style.marginBottom = DAI_UitkConstants.SpacingL;
            UIHelpers.SetBorderColor(sourcePanel, _uitk.ColorScheme.OUTLINE);
            contentColumn.Add(sourcePanel);

            Label descriptionLabel = new Label(
                "Scans saved assets across Assets, including closed scenes and prefabs. Dynamic-loading conventions require manual selection.")
            {
                style =
                {
                    whiteSpace = WhiteSpace.Normal,
                    color = _uitk.ColorScheme.TEXT_SECOND,
                    marginBottom = DAI_UitkConstants.SpacingS
                }
            };
            sourcePanel.Add(descriptionLabel);

            VisualElement folderFieldContainer = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center
                }
            };
            sourcePanel.Add(folderFieldContainer);

            _pathField = _uitk.TextField("Sprites Path", maxWidth: null);
            _pathField.value = NormalizeAssetsPath(spritesPath);
            _pathField.style.flexGrow = 1;
            _pathField.RegisterValueChangedCallback(evt =>
            {
                spritesPath = NormalizeAssetsPath(evt.newValue);
                if (spritesPath != evt.newValue)
                    _pathField.SetValueWithoutNotify(spritesPath);

                InvalidatePreview();
            });
            folderFieldContainer.Add(_pathField);

            CustomButton browseButton = _uitk.Button("…", BrowseForFolder);
            browseButton.style.width = DAI_UitkConstants.BrowseButtonWidth;
            browseButton.style.flexGrow = 0;
            browseButton.style.marginLeft = DAI_UitkConstants.SpacingXS;
            folderFieldContainer.Add(browseButton);

            VisualElement actions = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center,
                    marginBottom = DAI_UitkConstants.SpacingS
                }
            };
            contentColumn.Add(actions);

            _showUnusedToggle = _uitk.Toggle("Unused");
            _showUnusedToggle.value = true;
            _showUnusedToggle.RegisterValueChangedCallback(_ => RefreshVisibleCandidates());
            actions.Add(_showUnusedToggle);

            _showDynamicToggle = _uitk.Toggle("Dynamic risk");
            _showDynamicToggle.value = true;
            _showDynamicToggle.style.marginLeft = DAI_UitkConstants.SpacingS;
            _showDynamicToggle.RegisterValueChangedCallback(_ => RefreshVisibleCandidates());
            actions.Add(_showDynamicToggle);

            _summaryLabel = new Label("Not scanned.")
            {
                style =
                {
                    unityTextAlign = TextAnchor.MiddleCenter,
                    color = _uitk.ColorScheme.TEXT,
                    fontSize = DAI_UitkConstants.FontSizeNormal,
                    whiteSpace = WhiteSpace.Normal
                }
            };

            _listView = new ListView
            {
                name = "sprite-remover-candidate-list",
                itemsSource = _visibleCandidates,
                fixedItemHeight =
                    DAI_UitkConstants.IconSizeLarge +
                    DAI_UitkConstants.SpacingM * 2 +
                    DAI_UitkConstants.SpacingS,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                selectionType = SelectionType.None,
                reorderable = false,
                showAlternatingRowBackgrounds = AlternatingRowBackground.None,
                makeItem = MakeCandidateRow,
                bindItem = BindCandidateRow
            };
            _listView.style.flexGrow = 1;
            _listView.style.minHeight = 220;
            _listView.style.backgroundColor = _uitk.ColorScheme.BG;
            UIHelpers.SetRadius(_listView, DAI_UitkConstants.CornerRadius);
            contentColumn.Add(_listView);

            _statusLabel = new Label
            {
                name = "sprite-remover-status"
            };
            _statusLabel.style.whiteSpace = WhiteSpace.Normal;
            _statusLabel.style.marginTop = DAI_UitkConstants.SpacingS;
            _statusLabel.style.color = _uitk.ColorScheme.TEXT_SECOND;
            contentColumn.Add(_statusLabel);

            VisualElement bottomBar = new VisualElement
            {
                name = "sprite-remover-bottom-bar",
                style =
                {
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center,
                    paddingTop = DAI_UitkConstants.MarginPadding,
                    flexShrink = 0
                }
            };
            shell.Add(bottomBar);

            _helpButton = _uitk.HelpButton(() => _uitk.ToggleHelpPanel(_helpPanel));
            _helpButton.name = "sprite-remover-help-button";
            bottomBar.Add(_helpButton);
            bottomBar.Add(_uitk.Space5());

            VisualElement statsPanel = new VisualElement
            {
                name = "sprite-remover-stats",
                style =
                {
                    flexDirection = FlexDirection.Column,
                    justifyContent = Justify.Center,
                    backgroundColor = _uitk.ColorScheme.BUTTON,
                    height = DAI_UitkConstants.ButtonHeight
                }
            };
            UIHelpers.SetPadding(statsPanel, DAI_UitkConstants.MarginPadding / 2);
            UIHelpers.SetRadius(statsPanel, DAI_UitkConstants.CornerRadius);
            UIHelpers.SetBorderWidth(statsPanel, DAI_UitkConstants.BorderWidth);
            UIHelpers.SetBorderColor(statsPanel, _uitk.ColorScheme.OUTLINE);
            statsPanel.Add(_summaryLabel);
            bottomBar.Add(statsPanel);
            bottomBar.Add(_uitk.Space5());

            _scanButton = _uitk.Button("Scan project", Scan);
            _scanButton.name = "sprite-remover-scan-button";
            _scanButton.color = _uitk.ColorScheme.ACCENT_SECOND;
            _scanButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            bottomBar.Add(_scanButton);
            bottomBar.Add(_uitk.Space5());

            _moveButton = _uitk.Button("Move selected to Trash", MoveSelectedToTrash);
            _moveButton.name = "sprite-remover-move-button";
            _moveButton.color = _uitk.ColorScheme.RED;
            _moveButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            _moveButton.SetEnabled(false);
            bottomBar.Add(_moveButton);
        }

        public void RemoveCurrentSceneUnusedSprites()
        {
            Scan();
        }

        private void Scan()
        {
            if (!EnsureSavedScenes())
                return;

            RunScan();
        }

        private void RunScan()
        {
            if (!TryGetSpritePaths(out string[] spritePaths))
                return;

            _statusLabel.text = "Scanning saved project assets…";

            AssetUsageScanResult scanResult = AssetUsageFinder.ScanProject(
                spritePaths,
                includeAddressables: true);

            ApplyScanResult(spritePaths, scanResult);
        }

        private void ApplyScanResult(
            IReadOnlyCollection<string> spritePaths,
            AssetUsageScanResult scanResult)
        {
            SpriteRemovalPreview preview = SpriteRemovalPreviewBuilder.Build(
                spritePaths,
                scanResult);

            _scanResult = scanResult;
            _candidates.Clear();
            _candidates.AddRange(preview.Candidates);
            _summaryLabel.text =
                $"Total: {preview.TotalCount}. Used: {preview.UsedCount}. " +
                $"Unused: {preview.UnusedCount}. Dynamic risk: {preview.DynamicRiskCount}.";

            if (scanResult.IsComplete)
            {
                _statusLabel.text = preview.Candidates.Count == 0
                    ? "No removable sprites found."
                    : "Unused sprites selected. Dynamic-risk sprites left unchecked.";
            }
            else
            {
                _statusLabel.text =
                    "Scan incomplete. Trash action blocked.\n" +
                    FormatIssues(scanResult);
            }

            RefreshVisibleCandidates();
        }

        private bool TryGetSpritePaths(out string[] spritePaths)
        {
            spritesPath = NormalizeAssetsPath(spritesPath);
            _pathField.SetValueWithoutNotify(spritesPath);

            if (!IsAssetsPath(spritesPath) || !AssetDatabase.IsValidFolder(spritesPath))
            {
                spritePaths = Array.Empty<string>();
                _statusLabel.text = "Select an existing folder inside Assets.";
                InvalidatePreview(false);
                return false;
            }

            spritePaths = AssetDatabase.FindAssets("t:Sprite", new[] { spritesPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !string.IsNullOrEmpty(path))
                .Select(path => path.Replace('\\', '/'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return true;
        }

        private bool EnsureSavedScenes()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                _statusLabel.text = "Scan cancelled.";
                return false;
            }

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;

                if (scene.isDirty || string.IsNullOrEmpty(scene.path))
                {
                    _statusLabel.text =
                        "Save or close every dirty and untitled scene before scanning.";
                    return false;
                }
            }

            return true;
        }

        private void BrowseForFolder()
        {
            string selectedPath = EditorUtility.OpenFolderPanel(
                "Select Sprites Folder",
                GetBrowseStartPath(),
                "");

            if (string.IsNullOrEmpty(selectedPath))
                return;

            string normalizedPath = NormalizeAssetsPath(selectedPath);
            if (!IsAssetsPath(normalizedPath))
            {
                Debug.LogWarning(SharedLocKey.log_select_folder_inside_assets.Localize());
                _statusLabel.text = "Select a folder inside Assets.";
                return;
            }

            spritesPath = normalizedPath;
            _pathField.value = normalizedPath;
        }

        private string GetBrowseStartPath()
        {
            string normalizedPath = NormalizeAssetsPath(spritesPath);
            if (!IsAssetsPath(normalizedPath))
                return Application.dataPath;

            string relativePath = normalizedPath.Length == "Assets".Length
                ? string.Empty
                : normalizedPath.Substring("Assets/".Length);

            return Path.GetFullPath(Path.Combine(Application.dataPath, relativePath));
        }

        private static string NormalizeAssetsPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            string normalizedPath = path.Trim().Replace('\\', '/').TrimEnd('/');
            string dataPath = Application.dataPath.Replace('\\', '/').TrimEnd('/');

            if (string.Equals(normalizedPath, dataPath, StringComparison.OrdinalIgnoreCase))
                return "Assets";

            string dataPrefix = $"{dataPath}/";
            if (normalizedPath.StartsWith(dataPrefix, StringComparison.OrdinalIgnoreCase))
                return $"Assets/{normalizedPath.Substring(dataPrefix.Length)}";

            return normalizedPath;
        }

        private static bool IsAssetsPath(string path)
        {
            return string.Equals(path, "Assets", StringComparison.OrdinalIgnoreCase) ||
                   path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase);
        }

        private VisualElement MakeCandidateRow()
        {
            VisualElement item = new VisualElement
            {
                name = "sprite-remover-candidate-item",
                style =
                {
                    flexDirection = FlexDirection.Column,
                    flexGrow = 1,
                    minWidth = 0,
                    backgroundColor = _uitk.ColorScheme.CLEAR,
                    paddingBottom = DAI_UitkConstants.SpacingS
                }
            };

            VisualElement card = new VisualElement
            {
                name = "sprite-remover-candidate-card",
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexGrow = 1,
                    alignItems = Align.Center,
                    backgroundColor = _uitk.ColorScheme.GROUP,
                    paddingLeft = DAI_UitkConstants.SpacingM,
                    paddingRight = DAI_UitkConstants.SpacingM,
                    paddingTop = DAI_UitkConstants.SpacingM,
                    paddingBottom = DAI_UitkConstants.SpacingM
                }
            };
            UIHelpers.SetRadius(card, DAI_UitkConstants.CornerRadius);
            UIHelpers.SetBorderWidth(card, DAI_UitkConstants.BorderWidth);
            UIHelpers.SetBorderColor(card, _uitk.ColorScheme.OUTLINE);
            card.RegisterCallback<MouseEnterEvent>(_ =>
                card.style.backgroundColor = _uitk.ColorScheme.BUTTON);
            card.RegisterCallback<MouseLeaveEvent>(_ =>
                card.style.backgroundColor = _uitk.ColorScheme.GROUP);
            item.Add(card);

            Image preview = new Image
            {
                name = "sprite-remover-preview",
                scaleMode = ScaleMode.ScaleToFit,
                style =
                {
                    width = DAI_UitkConstants.IconSizeLarge,
                    height = DAI_UitkConstants.IconSizeLarge,
                    flexShrink = 0
                }
            };
            UIHelpers.SetRadius(preview, DAI_UitkConstants.CornerRadiusSmall);
            UIHelpers.SetBorderWidth(preview, DAI_UitkConstants.BorderWidth);
            UIHelpers.SetBorderColor(preview, _uitk.ColorScheme.OUTLINE);
            card.Add(preview);

            VisualElement textColumn = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Column,
                    flexGrow = 1,
                    minWidth = 0,
                    marginLeft = DAI_UitkConstants.SpacingM
                }
            };
            card.Add(textColumn);

            Label fileNameLabel = new Label
            {
                name = "sprite-remover-file-name",
                style =
                {
                    unityFontStyleAndWeight = FontStyle.Bold,
                    color = _uitk.ColorScheme.TEXT,
                    overflow = Overflow.Hidden,
                    textOverflow = TextOverflow.Ellipsis
                }
            };
            textColumn.Add(fileNameLabel);

            Label pathLabel = new Label
            {
                name = "sprite-remover-path",
                style =
                {
                    color = _uitk.ColorScheme.TEXT_SECOND,
                    fontSize = DAI_UitkConstants.FontSizeTiny,
                    overflow = Overflow.Hidden,
                    textOverflow = TextOverflow.Ellipsis
                }
            };
            textColumn.Add(pathLabel);

            Label kindLabel = new Label
            {
                name = "sprite-remover-kind",
                style =
                {
                    height = DAI_UitkConstants.IconSizeMedium,
                    minWidth = 72,
                    flexShrink = 0,
                    unityFontStyleAndWeight = FontStyle.Bold,
                    unityTextAlign = TextAnchor.MiddleCenter,
                    color = Color.white,
                    fontSize = DAI_UitkConstants.FontSizeTiny,
                    marginLeft = DAI_UitkConstants.SpacingM,
                    paddingLeft = DAI_UitkConstants.SpacingS,
                    paddingRight = DAI_UitkConstants.SpacingS
                }
            };
            UIHelpers.SetRadius(kindLabel, DAI_UitkConstants.CornerRadius);
            card.Add(kindLabel);

            Toggle selectionToggle = _uitk.Toggle(string.Empty);
            selectionToggle.name = "sprite-remover-selection";
            selectionToggle.style.width = DAI_UitkConstants.IconSizeMedium;
            selectionToggle.style.flexGrow = 0;
            selectionToggle.style.flexShrink = 0;
            selectionToggle.style.marginLeft = DAI_UitkConstants.SpacingM;
            selectionToggle.RegisterValueChangedCallback(evt =>
            {
                if (selectionToggle.userData is SpriteRemovalCandidate candidate)
                {
                    candidate.Selected = evt.newValue;
                    UpdateMoveButton();
                }
            });
            card.Add(selectionToggle);

            return item;
        }

        private void BindCandidateRow(VisualElement item, int index)
        {
            SpriteRemovalCandidate candidate = _visibleCandidates[index];
            VisualElement card =
                item.Q<VisualElement>("sprite-remover-candidate-card");
            Image preview = card.Q<Image>("sprite-remover-preview");
            Label fileNameLabel = card.Q<Label>("sprite-remover-file-name");
            Label pathLabel = card.Q<Label>("sprite-remover-path");
            Label kindLabel = card.Q<Label>("sprite-remover-kind");
            Toggle selectionToggle =
                card.Q<Toggle>("sprite-remover-selection");

            preview.image = AssetDatabase.LoadAssetAtPath<Texture2D>(candidate.Path);
            preview.tooltip = candidate.Path;
            fileNameLabel.text = Path.GetFileName(candidate.Path);
            selectionToggle.userData = candidate;
            selectionToggle.SetValueWithoutNotify(candidate.Selected);
            kindLabel.text = candidate.Kind == SpriteRemovalCandidateKind.Unused
                ? "Unused"
                : "Dynamic risk";
            kindLabel.style.backgroundColor =
                candidate.Kind == SpriteRemovalCandidateKind.Unused
                    ? _uitk.ColorScheme.RED
                    : _uitk.ColorScheme.ORANGE;
            pathLabel.text = candidate.Path;
            card.tooltip = candidate.Kind == SpriteRemovalCandidateKind.Unused
                ? candidate.Path
                : $"{candidate.Path}\n{FormatDynamicRisks(candidate.DynamicRisks)}";
        }

        private void RefreshVisibleCandidates()
        {
            _visibleCandidates.Clear();
            _visibleCandidates.AddRange(_candidates.Where(candidate =>
                candidate.Kind == SpriteRemovalCandidateKind.Unused
                    ? _showUnusedToggle.value
                    : _showDynamicToggle.value));

            _listView?.RefreshItems();
            UpdateMoveButton();
        }

        private void UpdateMoveButton()
        {
            bool canMove = _scanResult?.IsComplete == true &&
                           _candidates.Any(candidate => candidate.Selected);
            _moveButton?.SetEnabled(canMove);
        }

        private void InvalidatePreview(bool updateStatus = true)
        {
            _scanResult = null;
            _candidates.Clear();
            _visibleCandidates.Clear();
            _listView?.RefreshItems();

            if (_summaryLabel != null)
                _summaryLabel.text = "Not scanned.";

            if (updateStatus && _statusLabel != null)
                _statusLabel.text = "Path changed. Scan again.";

            UpdateMoveButton();
        }

        private static string FormatDynamicRisks(
            IReadOnlyList<AssetDynamicUsageRisk> risks)
        {
            return string.Join(
                ", ",
                risks.Select(risk =>
                    string.IsNullOrEmpty(risk.Detail)
                        ? risk.Kind.ToString()
                        : $"{risk.Kind} ({risk.Detail})"));
        }

        private static string FormatIssues(AssetUsageScanResult scanResult)
        {
            return string.Join(
                "\n",
                scanResult.Issues
                    .Take(5)
                    .Select(issue =>
                        $"{issue.Source}: {issue.AssetPath} {issue.Message}".Trim()));
        }

        private void MoveSelectedToTrash()
        {
            if (_scanResult?.IsComplete != true)
            {
                _statusLabel.text = "Run a complete scan before moving assets.";
                return;
            }

            SpriteRemovalCandidate[] selectedCandidates = _candidates
                .Where(candidate => candidate.Selected)
                .ToArray();

            if (selectedCandidates.Length == 0)
                return;

            if (!EnsureSavedScenes() ||
                !TryGetSpritePaths(out string[] currentSpritePaths))
            {
                return;
            }

            if (!RevalidateSelection(
                    selectedCandidates,
                    currentSpritePaths,
                    out AssetUsageScanResult revalidation))
            {
                RunScan();
                _statusLabel.text = revalidation.IsComplete
                    ? "Project changed. Review refreshed results."
                    : "Revalidation incomplete. Trash action blocked.\n" +
                      FormatIssues(revalidation);
                return;
            }

            int dynamicRiskCount = selectedCandidates.Count(candidate =>
                candidate.Kind == SpriteRemovalCandidateKind.PotentialDynamicUsage);
            string dynamicWarning = dynamicRiskCount == 0
                ? string.Empty
                : $"\n\n{dynamicRiskCount} selected sprite(s) use dynamic-loading conventions.";

            bool confirmed = EditorUtility.DisplayDialog(
                "Move sprites to Trash",
                $"Move {selectedCandidates.Length} selected sprite asset(s) to Trash?" +
                dynamicWarning,
                "Move to Trash",
                "Cancel");

            if (!confirmed)
                return;

            List<string> failedPaths = new List<string>();
            int movedCount = 0;

            foreach (SpriteRemovalCandidate candidate in selectedCandidates)
            {
                if (AssetDatabase.MoveAssetToTrash(candidate.Path))
                    movedCount++;
                else
                    failedPaths.Add(candidate.Path);
            }

            AssetDatabase.Refresh();
            Debug.Log(SharedLocKey.log_sprites_removed.Localize(movedCount));

            RunScan();

            if (failedPaths.Count == 0)
            {
                _statusLabel.text = $"Moved {movedCount} sprite asset(s) to Trash.";
            }
            else
            {
                _statusLabel.text =
                    $"Moved {movedCount} sprite asset(s). Failed: {failedPaths.Count}.\n" +
                    string.Join("\n", failedPaths.Take(5));
                Debug.LogError(_statusLabel.text);
            }
        }

        private static bool RevalidateSelection(
            IReadOnlyCollection<SpriteRemovalCandidate> selectedCandidates,
            IReadOnlyCollection<string> currentSpritePaths,
            out AssetUsageScanResult revalidation)
        {
            string[] selectedPaths = selectedCandidates
                .Select(candidate => candidate.Path)
                .ToArray();

            revalidation = AssetUsageFinder.ScanProject(
                selectedPaths,
                includeAddressables: true);

            if (!revalidation.IsComplete)
                return false;

            HashSet<string> currentPathSet = new HashSet<string>(
                currentSpritePaths,
                StringComparer.OrdinalIgnoreCase);

            SpriteRemovalPreview preview = SpriteRemovalPreviewBuilder.Build(
                selectedPaths,
                revalidation);
            Dictionary<string, SpriteRemovalCandidate> revalidatedByPath =
                preview.Candidates.ToDictionary(
                    candidate => candidate.Path,
                    candidate => candidate,
                    StringComparer.OrdinalIgnoreCase);

            foreach (SpriteRemovalCandidate selectedCandidate in selectedCandidates)
            {
                if (!currentPathSet.Contains(selectedCandidate.Path) ||
                    !revalidatedByPath.TryGetValue(
                        selectedCandidate.Path,
                        out SpriteRemovalCandidate currentCandidate) ||
                    !string.Equals(
                        selectedCandidate.RiskSignature,
                        currentCandidate.RiskSignature,
                        StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
