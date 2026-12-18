using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace VillageGenerations
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "local.villagegenerations.goingmedieval";
        public const string PluginName = "Village Generations";
        public const string PluginVersion = "0.4.1";
        private string previousGameDirectory;
        private object failedStateVillage;
        // Roughly 80% cumulative chance over 24 eligible daily rolls.
        private const float DefaultConceptionChance = 0.065f;

        internal static Plugin Instance;
        internal ConfigEntry<bool> EnabledSetting;
        internal ConfigEntry<float> DailyConceptionChance;
        internal ConfigEntry<int> GestationDays;
        internal ConfigEntry<bool> PreventConceptionWhileNursing;
        internal ConfigEntry<int> MinimumParentAge;
        internal ConfigEntry<int> MaximumFatherAge;
        internal ConfigEntry<int> MinimumFemalePregnancyAge;
        internal ConfigEntry<int> MaximumFemalePregnancyAge;
        internal ConfigEntry<float> MinimumConceptionAffection;
        internal ConfigEntry<int> PopulationCap;
        internal ConfigEntry<float> PregnancyWeightIncrease;
        internal ConfigEntry<float> UnpairedDailyConceptionChance;
        internal readonly System.Random Random = new System.Random();

        private Harmony harmony;
        private readonly HashSet<string> pregnantIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<object, FamilyLink> childApprentices = new Dictionary<object, FamilyLink>();
        private readonly HashSet<string> nursingMotherIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<object> infantsInCare = new HashSet<object>();
        private readonly HashSet<string> registeredEffectsLogged = new HashSet<string>(StringComparer.Ordinal);
        private string activeSavePath = String.Empty;
        private SaveState runtimeState;
        private object runtimeVillage;
        private bool affectionApiWarningLogged;
        private string selectedPartnerA = String.Empty;
        private string selectedPartnerB = String.Empty;
        private GameObject uiRoot;
        private GameObject familyUiPanel;
        private GameObject settingsUiPanel;
        private RectTransform familyListContent;
        private Text selectedAUiText;
        private Text selectedBUiText;
        private Text enabledUiText;
        private Sprite uiWhiteSprite;
        private readonly Dictionary<string, Text> settingsUiValues = new Dictionary<string, Text>(StringComparer.Ordinal);

        internal void LogPatchError(string message)
        {
            Logger.LogError(message);
        }

        private void Awake()
        {
            Instance = this;
            archiveRoot = Path.Combine(Application.persistentDataPath, "VillageGenerations", "Backups");
            previousGameDirectory = Config.Bind("Migration", "PreviousGameDirectory", "",
                "Optional old installation containing BepInEx. Only for importing pre-0.4.1 saves. Clear after migration.").Value;
            EnabledSetting = Config.Bind("General", "Enabled", true, "Enable natural settler reproduction.");
            DailyConceptionChance = Config.Bind("Reproduction", "DailyConceptionChance", DefaultConceptionChance,
                "Daily conception chance for a designated eligible spouse pair.");
            PreventConceptionWhileNursing = Config.Bind("Reproduction", "PreventConceptionWhileNursing", true,
                "Prevent a mother from conceiving while a living child under two is in the settlement.");
            GestationDays = Config.Bind("Reproduction", "GestationDays", 30,
                "In-game days between conception and the new settler joining the village.");
            MinimumParentAge = Config.Bind("Reproduction", "MinimumParentAge", 16,
                new ConfigDescription("Minimum age for male settlers eligible to father a child.", new AcceptableValueRange<int>(14, 100)));
            MaximumFatherAge = Config.Bind("Reproduction", "MaximumFatherAge", 60,
                "Maximum age for a male settler to father a child, inclusive.");
            MinimumFemalePregnancyAge = Config.Bind("Reproduction", "MinimumFemalePregnancyAge", 16,
                new ConfigDescription("Minimum age for a female settler to become pregnant.", new AcceptableValueRange<int>(14, 100)));
            MaximumFemalePregnancyAge = Config.Bind("Reproduction", "MaximumFemalePregnancyAge", 45,
                "Maximum age for a female settler to become pregnant, inclusive.");
            MinimumConceptionAffection = Config.Bind("Reproduction", "MinimumConceptionAffection", 80f,
                "Required mutual affection for conception; the game's default Good Friend threshold is 80.");
            PopulationCap = Config.Bind("Reproduction", "PopulationCap", 30,
                "Maximum number of settlers, including pregnancies already in progress.");
            PregnancyWeightIncrease = Config.Bind("Pregnancy", "WeightCoefficientIncrease", 0.15f,
                "Amount added to the mother's weight coefficient during pregnancy; restored after birth.");
            UnpairedDailyConceptionChance = Config.Bind("Reproduction", "UnpairedDailyConceptionChance", DefaultConceptionChance,
                "Daily conception chance when parents are selected randomly without a designated spouse.");

            harmony = new Harmony(PluginGuid);
            agingMode = Config.Bind("Family", "AgingMode", AgingMode.Normal, "Normal, ChildrenOnly, or Everyone. Calendar seasons retain their normal length.");
#if REPRODUCTION_TEST
            InitializeReproductionTest();
#else
            gameVersion = Application.version;
            autoEnable = Config.Bind("General", "AutoEnable", false, "Enable by default when loading a settlement, even if the menu is unavailable. Restart after editing.").Value;
            hideControls = Config.Bind("General", "HideControls", false, "Hide mod UI for troubleshooting. Activation still uses AutoEnable.").Value;
            RunFeature("Controls", StartControls);
            menuDiagnosticDeadline = Time.realtimeSinceStartup + 20f;
            Logger.LogInfo("Menu diagnostics started. Unity=" + Application.unityVersion +
                ", application version=" + Application.version + ".");
            foreach (Type patch in new[] { typeof(WorkerManagerLoadPatch), typeof(SaveSnapshotPatch), typeof(ManualSaveSnapshotPatch),
                typeof(MainMenuInitializationPatch), typeof(WorldTimeTickPatch), typeof(PregnancyCombatPatch),
                typeof(HumanoidDeathPatch), typeof(WorkerBanishPatch),
                typeof(InfantJobSchedulerPatch), typeof(InfantJobStartPatch), typeof(ChildWorkExperiencePatch), typeof(ChildBirthdayPatch),
                typeof(CoupleBedroomEffectPatch), typeof(CoupleRoleBedroomPatch), typeof(MissingMoodEffectNamePatch), typeof(MissingMoodTooltipPatch),
                typeof(WorkerSocialSpousePatch) })
            {
                RunFeature(patch.Name, () =>
                {
                    var methods = harmony.CreateClassProcessor(patch).Patch();
                    if (methods == null || methods.Count == 0) throw new MissingMethodException(patch.Name);
                    installedPatches++;
                });
            }
            ReportStartup();
#endif
            Logger.LogInfo("Village Generations loaded. Settlers are created through the game's WorkerController.");
        }

        internal void InitializeMenu(string entryPoint)
        {
            if (uiRoot != null) return;
            Canvas.willRenderCanvases -= InitializeUiFromRenderedMenu;
            Logger.LogInfo("Initializing menu from " + entryPoint + ". Screen=" + Screen.width + "x" + Screen.height);
            try
            {
                EnsureUi();
            }
            catch (Exception exception)
            {
                Logger.LogError("Could not initialize the Village Generations menu: " + exception);
            }
        }

        private void InitializeUiFromRenderedMenu()
        {
            if (Screen.width < 640 || Screen.height < 400) return;
            Type menuType = AccessTools.TypeByName("NSMedieval.UI.MainMenuView");
            if (menuType == null || UnityEngine.Object.FindObjectOfType(menuType) == null) return;
            InitializeMenu("rendered MainMenuView");
        }

        private void Update()
        {
#if REPRODUCTION_TEST
            PollTestCommand();
            PollTestChildAppearance();
#else
            if (hideControls) return;
#endif
            bool controlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (controlHeld && Input.GetKeyDown(KeyCode.F7)) ToggleFamilyUi();
            if (controlHeld && Input.GetKeyDown(KeyCode.F8)) ToggleSettingsUi();

        }

#if !REPRODUCTION_TEST
        private bool compactSettingsOpen;
        private bool compactFamilyOpen;
        private bool enableNextSettlement => menuChoice ?? autoEnable;
        private bool settlementEnabled;
        private bool mainMenuWasVisible;
        private Behaviour homeView;
        private Type homeViewType;
        private float nextHomeLookup;
        private float menuDiagnosticDeadline;
        private bool reportedMenuDelay;
        private bool reportedHomeButtonDraw;
        private float nextDayCheck;
        private readonly List<FamilyMenuRow> familyMenuRows = new List<FamilyMenuRow>();
        private bool refreshFamilyRows;

        private sealed class FamilyMenuRow
        {
            public string Id;
            public string Label;
        }

        internal bool PollCalendar()
        {
            if (!GameplayEnabled || Time.unscaledTime < nextDayCheck) return false;
            nextDayCheck = Time.unscaledTime + 0.5f;
            return true;
        }

        internal void CaptureSettlementChoice()
        {
            if (!settlementLoaded) settlementEnabled = enableNextSettlement;
            settlementLoaded = true;
            settlementStatus = (settlementEnabled ? "开启" : "关闭") + (menuChoice.HasValue ? "（菜单）" : "（配置）");
            ReportStartup();
            compactSettingsOpen = false;
            compactFamilyOpen = false;
            familyMenuRows.Clear();
            nextDayCheck = 0f;
            Logger.LogInfo("Settlement loaded with Village Generations " + (settlementEnabled ? "ON" : "OFF"));
        }

        internal void RegisterMainMenu(object view)
        {
            if (hideControls || !(view is Behaviour menu) || homeView == menu) return;
            homeView = menu;
            menuStatus = "已识别主菜单";
            ReportStartup();
            Logger.LogInfo("Main menu registered for Village Generations controls.");
        }

        private bool IsHomeVisible()
        {
            // A menu can be recreated, or become active after its Start callback.
            if (!settlementLoaded && (homeView == null || !homeView.isActiveAndEnabled) && Time.realtimeSinceStartup >= nextHomeLookup)
            {
                nextHomeLookup = Time.realtimeSinceStartup + 1f;
                homeViewType = homeViewType ?? AccessTools.TypeByName("NSMedieval.UI.MainMenuView");
                if (homeViewType != null)
                {
                    foreach (UnityEngine.Object view in UnityEngine.Object.FindObjectsOfType(homeViewType))
                    {
                        if (!(view is Behaviour menu) || !menu.isActiveAndEnabled) continue;
                        RegisterMainMenu(menu);
                        break;
                    }
                }
            }
            return homeView != null && homeView.isActiveAndEnabled;
        }
        private Vector2 compactSettingsScroll;

        // The small IMGUI fallback is independent of the game's EventSystem.
        internal void UpdateMenuState()
        {
            bool onHome = IsHomeVisible();
            if (onHome && !mainMenuWasVisible)
            {
                if (settlementLoaded) menuChoice = null;
                settlementLoaded = false;
                settlementEnabled = false;
                RunFeature("Clear visuals", ClearFamilyVisuals);
                compactSettingsOpen = true;
                compactFamilyOpen = false;
                if (familyUiPanel != null) familyUiPanel.SetActive(false);
                if (settingsUiPanel != null) settingsUiPanel.SetActive(false);
            }
            mainMenuWasVisible = onHome;
            if (!reportedHomeButtonDraw && !reportedMenuDelay && Time.realtimeSinceStartup >= menuDiagnosticDeadline)
            {
                reportedMenuDelay = true;
                menuStatus = "等待超过 20 秒，主菜单激活=" + onHome + "，类型已找到=" + (homeViewType != null || homeView != null);
                ReportStartup();
                Logger.LogWarning("Main-menu button has not reached a repaint after 20 seconds. " +
                    "Menu type found=" + (homeViewType != null || homeView != null) +
                    ", active menu=" + onHome + ", screen=" + Screen.width + "x" + Screen.height + ".");
            }
        }

        internal void DrawMainControls()
        {
            if (Screen.width < 600 || Screen.height < 400) return;
            bool onHome = !settlementLoaded;
            if (!onHome && !settlementEnabled) return;
            GUI.depth = -1000;
            if (GUI.Button(new Rect(20, 72, 185, 42), "Village Generations")) compactSettingsOpen = !compactSettingsOpen;
            if (mainMenuWasVisible && !reportedHomeButtonDraw && Event.current.type == EventType.Repaint)
            {
                reportedHomeButtonDraw = true;
                menuStatus = "主菜单按钮已执行绘制";
                ReportStartup();
                Logger.LogInfo("Main-menu button reached its first repaint. Screen=" +
                    Screen.width + "x" + Screen.height + ".");
            }
            if (!compactSettingsOpen) return;
            GUILayout.BeginArea(new Rect(20, 120, 470, Math.Min(Screen.height - 140, 650)), GUI.skin.box);
            GUILayout.BeginHorizontal(); GUILayout.Label("Village Generations settings");
            if (GUILayout.Button("Close", GUILayout.Width(80))) compactSettingsOpen = false;
            GUILayout.EndHorizontal();
            compactSettingsScroll = GUILayout.BeginScrollView(compactSettingsScroll);
            GUILayout.BeginHorizontal();
            GUILayout.Label((onHome ? "Next settlement: " + (enableNextSettlement ? "ON" : "OFF") :
                "Current settlement: " + (settlementEnabled ? "ON" : "OFF")));
            if (onHome && GUILayout.Button(enableNextSettlement ? "Turn OFF" : "Turn ON", GUILayout.Width(105)))
            {
                menuChoice = !enableNextSettlement;
                Logger.LogInfo("Next settlement: " + (enableNextSettlement ? "ON" : "OFF"));
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(onHome ? "Choose before loading. Config default: " + (autoEnable ? "ON" : "OFF") :
                "Change activation from the main menu before loading a settlement.");
            if (!onHome && settlementEnabled)
            {
                if (GUILayout.Button(compactFamilyOpen ? "Back to settings" : "Family and marriage"))
                {
                    compactFamilyOpen = !compactFamilyOpen;
                    refreshFamilyRows = compactFamilyOpen;
                }
                if (compactFamilyOpen)
                {
                    DrawCompactFamily();
                    GUILayout.EndScrollView();
                    GUILayout.EndArea();
                    return;
                }
            }
            GUILayout.Label("已婚：每对符合条件的夫妻每天独立检定。\n全村无有效婚姻时：随机配对检定，每名村民每天最多参与一次。");
            CompactFloat("已婚受孕概率（%）", DailyConceptionChance, 0.005f, 0f, 1f, 100f);
            CompactFloat("未婚受孕概率（%）", UnpairedDailyConceptionChance, 0.005f, 0f, 1f, 100f);
            bool preventWhileNursing = GUILayout.Toggle(PreventConceptionWhileNursing.Value, "哺乳期不怀孕（最小的孩子未满 2 岁）");
            if (preventWhileNursing != PreventConceptionWhileNursing.Value)
                SetConfigValue(PreventConceptionWhileNursing, preventWhileNursing);
            CompactInt("Gestation days", GestationDays, 1, 365);
            CompactInt("Minimum father age", MinimumParentAge, 14, MaximumFatherAge.Value);
            CompactInt("Maximum father age", MaximumFatherAge, MinimumParentAge.Value, 100);
            CompactInt("Minimum pregnancy age", MinimumFemalePregnancyAge, 14, MaximumFemalePregnancyAge.Value);
            CompactInt("Maximum pregnancy age", MaximumFemalePregnancyAge, MinimumFemalePregnancyAge.Value, 100);
            CompactFloat("Minimum mutual affection", MinimumConceptionAffection, 5f, 0f, 100f, 1f);
            CompactInt("Population cap", PopulationCap, 1, 500);
            DrawAgingMode();
            CompactFloat("Pregnancy weight increase", PregnancyWeightIncrease, 0.01f, 0f, 2f, 1f);
            if (GUILayout.Button("Restore defaults")) RestoreDefaultSettings();
            GUILayout.Label("Changes are saved to the BepInEx config file.");
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }

        private void RefreshCompactFamily()
        {
            familyMenuRows.Clear();
            if (!TryLoadState(out SaveState state, out _, out _)) return;
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            if (manager == null) return;
            IList<object> workers = GetFamilyWorkers(manager);
            foreach (object worker in workers)
            {
                ParentCandidate candidate = MakeCandidate(worker);
                if (candidate == null || candidate.Age < Math.Max(18, MinimumParentAge.Value)) continue;
                familyMenuRows.Add(new FamilyMenuRow
                {
                    Id = candidate.Id,
                    Label = FormatFamilyWorker(worker, candidate, state, workers)
                });
            }
        }

        private string FormatFamilyWorker(object worker, ParentCandidate candidate, SaveState state, IList<object> workers)
        {
            string label = GetFamilyDisplayName(worker, candidate.Id) + " (" + candidate.Age + ")";
            string spouseId = state == null ? String.Empty : GetActiveSpouseId(state, candidate.Id);
            if (String.IsNullOrEmpty(spouseId)) return label;

            object spouse = FindWorkerById(workers, spouseId);
            return label + "  ·  配偶：" + GetFamilyDisplayName(spouse, "#" + spouseId);
        }

        private static string GetFamilyDisplayName(object worker, string fallback)
        {
            if (worker == null) return fallback;
            MethodInfo getName = AccessTools.Method(worker.GetType(), "GetFullName");
            string name = Convert.ToString(getName?.Invoke(worker, null));
            return String.IsNullOrWhiteSpace(name) ? fallback : name;
        }

        private void DrawCompactFamily()
        {
            if (refreshFamilyRows && Event.current.type == EventType.Layout)
            {
                refreshFamilyRows = false;
                RefreshCompactFamily();
            }
            if (familyTreePerson != null)
            {
                DrawFamilyTree();
                return;
            }
            GUILayout.Label("A: " + selectedPartnerA + "    B: " + selectedPartnerB);
            foreach (FamilyMenuRow row in familyMenuRows)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(row.Label);
                if (GUILayout.Button("A", GUILayout.Width(42))) selectedPartnerA = row.Id;
                if (GUILayout.Button("B", GUILayout.Width(42))) selectedPartnerB = row.Id;
                if (GUILayout.Button("家谱", GUILayout.Width(58))) RefreshFamilyTree(row.Id);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Wedding ceremony")) { MarrySelectedWorkers(); refreshFamilyRows = true; }
            if (GUILayout.Button("Divorce A")) { DivorceSelectedWorker(); refreshFamilyRows = true; }
            if (GUILayout.Button("Refresh")) refreshFamilyRows = true;
            GUILayout.EndHorizontal();
        }

        private void CompactInt(string label, ConfigEntry<int> setting, int min, int max)
        {
            GUILayout.BeginHorizontal(); GUILayout.Label(label, GUILayout.Width(270));
            if (GUILayout.Button("-", GUILayout.Width(35))) SetConfigValue(setting, Mathf.Clamp(setting.Value - 1, min, max));
            GUILayout.Label(setting.Value.ToString(), GUILayout.Width(45));
            if (GUILayout.Button("+", GUILayout.Width(35))) SetConfigValue(setting, Mathf.Clamp(setting.Value + 1, min, max));
            GUILayout.EndHorizontal();
        }

        private void CompactFloat(string label, ConfigEntry<float> setting, float step, float min, float max, float displayFactor)
        {
            GUILayout.BeginHorizontal(); GUILayout.Label(label, GUILayout.Width(270));
            if (GUILayout.Button("-", GUILayout.Width(35))) SetConfigValue(setting, Mathf.Clamp(setting.Value - step, min, max));
            GUILayout.Label((setting.Value * displayFactor).ToString("0.##"), GUILayout.Width(45));
            if (GUILayout.Button("+", GUILayout.Width(35))) SetConfigValue(setting, Mathf.Clamp(setting.Value + step, min, max));
            GUILayout.EndHorizontal();
        }
#endif

        private void EnsureUi()
        {
            if (uiRoot != null) return;
            GameObject canvasObject = new GameObject("VillageGenerations_UI", typeof(RectTransform), typeof(Canvas));
            UnityEngine.Object.DontDestroyOnLoad(canvasObject);
            RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
            canvasRect.anchorMin = Vector2.zero;
            canvasRect.anchorMax = Vector2.one;
            canvasRect.offsetMin = Vector2.zero;
            canvasRect.offsetMax = Vector2.zero;
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32767;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvas.overrideSorting = true;
            canvasObject.AddComponent<GraphicRaycaster>();
            uiRoot = canvasObject;

            Texture2D whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            whiteTexture.SetPixel(0, 0, Color.white);
            whiteTexture.Apply();
            uiWhiteSprite = Sprite.Create(whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            UnityEngine.Object.DontDestroyOnLoad(whiteTexture);
            UnityEngine.Object.DontDestroyOnLoad(uiWhiteSprite);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Logger.LogInfo("Village Generations UI resources: rootRect=" + (canvasRect != null) + ", font=" + (font == null ? "missing" : font.name) + ", screen=" + Screen.width + "x" + Screen.height + ".");
            GameObject launcher = CreateUiPanel("VGLauncher", canvasObject.transform, new Vector2(1f, 1f), new Vector2(-16f, -16f), new Vector2(250f, 58f));
            CreateUiButton("Family", launcher.transform, font, new Vector2(10f, 8f), new Vector2(108f, 42f), delegate { ToggleFamilyUi(); });
            CreateUiButton("Settings", launcher.transform, font, new Vector2(128f, 8f), new Vector2(108f, 42f), delegate { ToggleSettingsUi(); });

            BuildFamilyUi(font);
            BuildSettingsUi(font);
            familyUiPanel.SetActive(false);
            settingsUiPanel.SetActive(false);

            Logger.LogInfo("Village Generations UI ready. Use the top-right buttons or Ctrl+F7/Ctrl+F8.");
        }

        private GameObject CreateUiPanel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panel.transform.SetParent(parent, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = panel.GetComponent<Image>();
            image.sprite = uiWhiteSprite;
            image.color = new Color(0.08f, 0.08f, 0.08f, 0.94f);
            return panel;
        }

        private Text CreateUiText(string value, Transform parent, Font font, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment)
        {
            GameObject label = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            label.transform.SetParent(parent, false);
            RectTransform rect = label.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(position.x, -position.y);
            rect.sizeDelta = size;
            Text text = label.GetComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private Button CreateUiButton(string value, Transform parent, Font font, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            GameObject buttonObject = new GameObject(value + "Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(position.x, -position.y);
            rect.sizeDelta = size;
            Image image = buttonObject.GetComponent<Image>();
            image.sprite = uiWhiteSprite;
            image.color = new Color(0.22f, 0.32f, 0.42f, 1f);
            Button button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            CreateUiText(value, buttonObject.transform, font, Vector2.zero, size, 17, TextAnchor.MiddleCenter).rectTransform.sizeDelta = size;
            return button;
        }

        private void ToggleFamilyUi()
        {
            if (uiRoot == null || familyUiPanel == null) return;
            bool open = !familyUiPanel.activeSelf;
            familyUiPanel.SetActive(open);
            if (open) RefreshFamilyUi();
        }

        private void ToggleSettingsUi()
        {
            if (uiRoot == null || settingsUiPanel == null) return;
            settingsUiPanel.SetActive(!settingsUiPanel.activeSelf);
            RefreshSettingsUi();
        }

        private void BuildFamilyUi(Font font)
        {
            familyUiPanel = CreateUiPanel("FamilyPanel", uiRoot.transform, new Vector2(1f, 1f), new Vector2(-16f, -86f), new Vector2(600f, 660f));
            CreateUiText("Family and marriage", familyUiPanel.transform, font, new Vector2(18f, 14f), new Vector2(400f, 32f), 22, TextAnchor.MiddleLeft);
            CreateUiButton("Close", familyUiPanel.transform, font, new Vector2(510f, 12f), new Vector2(72f, 34f), delegate { familyUiPanel.SetActive(false); });
            selectedAUiText = CreateUiText("A: (none)", familyUiPanel.transform, font, new Vector2(18f, 56f), new Vector2(265f, 32f), 16, TextAnchor.MiddleLeft);
            selectedBUiText = CreateUiText("B: (none)", familyUiPanel.transform, font, new Vector2(300f, 56f), new Vector2(280f, 32f), 16, TextAnchor.MiddleLeft);
            CreateUiButton("Wedding ceremony", familyUiPanel.transform, font, new Vector2(18f, 96f), new Vector2(250f, 40f), delegate { MarrySelectedWorkers(); RefreshFamilyUi(); });
            CreateUiButton("Divorce A", familyUiPanel.transform, font, new Vector2(282f, 96f), new Vector2(140f, 40f), delegate { DivorceSelectedWorker(); RefreshFamilyUi(); });
            CreateUiText("Choose A and B from the adult settler list below.", familyUiPanel.transform, font, new Vector2(18f, 145f), new Vector2(540f, 28f), 14, TextAnchor.MiddleLeft);

            GameObject viewportObject = new GameObject("WorkerViewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
            viewportObject.transform.SetParent(familyUiPanel.transform, false);
            RectTransform viewport = viewportObject.GetComponent<RectTransform>();
            viewport.anchorMin = new Vector2(0f, 1f); viewport.anchorMax = new Vector2(0f, 1f); viewport.pivot = new Vector2(0f, 1f);
            viewport.anchoredPosition = new Vector2(18f, -180f); viewport.sizeDelta = new Vector2(564f, 460f);
            viewportObject.GetComponent<Image>().sprite = uiWhiteSprite;
            viewportObject.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.12f, 0.75f);
            viewportObject.GetComponent<Mask>().showMaskGraphic = false;
            GameObject content = new GameObject("WorkerList", typeof(RectTransform));
            content.transform.SetParent(viewportObject.transform, false);
            familyListContent = content.GetComponent<RectTransform>();
            familyListContent.anchorMin = new Vector2(0f, 1f); familyListContent.anchorMax = new Vector2(1f, 1f); familyListContent.pivot = new Vector2(0.5f, 1f);
            familyListContent.anchoredPosition = Vector2.zero; familyListContent.sizeDelta = new Vector2(0f, 0f);
            ScrollRect scroll = familyUiPanel.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = familyListContent; scroll.horizontal = false; scroll.vertical = true;
        }

        private void RefreshFamilyUi()
        {
            EnsureUi();
            if (selectedAUiText != null) selectedAUiText.text = "A: " + GetWorkerDisplayNameById(selectedPartnerA);
            if (selectedBUiText != null) selectedBUiText.text = "B: " + GetWorkerDisplayNameById(selectedPartnerB);
            for (int i = familyListContent.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(familyListContent.GetChild(i).gameObject);
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            IList<object> workers = manager == null ? new List<object>() : GetFamilyWorkers(manager);
            TryLoadState(out SaveState state, out _, out _);
            float rowY = 4f;
            int rows = 0;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (object worker in workers)
            {
                ParentCandidate candidate = MakeCandidate(worker);
                if (candidate == null || candidate.Age < Math.Max(18, MinimumParentAge.Value)) continue;
                GameObject row = new GameObject("WorkerRow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                row.transform.SetParent(familyListContent, false);
                RectTransform rowRect = row.GetComponent<RectTransform>();
                rowRect.anchorMin = new Vector2(0f, 1f); rowRect.anchorMax = new Vector2(1f, 1f); rowRect.pivot = new Vector2(0.5f, 1f);
                rowRect.anchoredPosition = new Vector2(0f, -rowY); rowRect.sizeDelta = new Vector2(0f, 38f);
                Image rowImage = row.GetComponent<Image>();
                rowImage.sprite = uiWhiteSprite;
                rowImage.color = (rows++ % 2 == 0) ? new Color(0.19f, 0.19f, 0.19f, 0.9f) : new Color(0.14f, 0.14f, 0.14f, 0.9f);
                Text label = CreateUiText(FormatFamilyWorker(worker, candidate, state, workers), row.transform, font, new Vector2(8f, 2f), new Vector2(426f, 34f), 15, TextAnchor.MiddleLeft);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 11;
                label.resizeTextMaxSize = 15;
                string workerId = candidate.Id;
                CreateUiButton("A", row.transform, font, new Vector2(442f, 2f), new Vector2(48f, 34f), delegate { selectedPartnerA = workerId; RefreshFamilyUi(); });
                CreateUiButton("B", row.transform, font, new Vector2(496f, 2f), new Vector2(48f, 34f), delegate { selectedPartnerB = workerId; RefreshFamilyUi(); });
                rowY += 40f;
            }
            familyListContent.sizeDelta = new Vector2(0f, rowY);
        }

        private void BuildSettingsUi(Font font)
        {
            settingsUiPanel = CreateUiPanel("SettingsPanel", uiRoot.transform, new Vector2(1f, 1f), new Vector2(-16f, -86f), new Vector2(600f, 660f));
            CreateUiText("Village Generations settings", settingsUiPanel.transform, font, new Vector2(18f, 14f), new Vector2(430f, 32f), 22, TextAnchor.MiddleLeft);
            CreateUiButton("Close", settingsUiPanel.transform, font, new Vector2(510f, 12f), new Vector2(72f, 34f), delegate { settingsUiPanel.SetActive(false); });
            enabledUiText = CreateUiText("Natural reproduction: ON", settingsUiPanel.transform, font, new Vector2(18f, 56f), new Vector2(360f, 38f), 17, TextAnchor.MiddleLeft);


            float y = 110f;
            AddFloatUiSetting("已婚受孕概率", "marriedChance", DailyConceptionChance, 0.005f, true, 0f, 1f, font, ref y);
            AddFloatUiSetting("未婚受孕概率", "unpairedChance", UnpairedDailyConceptionChance, 0.005f, true, 0f, 1f, font, ref y);
            AddIntUiSetting("Gestation days", "gestation", GestationDays, 1, 1, 365, font, ref y);
            AddIntUiSetting("Minimum father age", "fatherAge", MinimumParentAge, 1, 14, 100, font, ref y);
            AddIntUiSetting("Minimum pregnancy age", "minPregAge", MinimumFemalePregnancyAge, 1, 14, MaximumFemalePregnancyAge.Value, font, ref y);
            AddIntUiSetting("Maximum pregnancy age", "maxPregAge", MaximumFemalePregnancyAge, 1, MinimumFemalePregnancyAge.Value, 100, font, ref y);
            AddFloatUiSetting("Minimum mutual affection", "affection", MinimumConceptionAffection, 5f, false, 0f, 100f, font, ref y);
            AddIntUiSetting("Population cap", "population", PopulationCap, 1, 1, 500, font, ref y);
            AddFloatUiSetting("Pregnancy weight increase", "weight", PregnancyWeightIncrease, 0.01f, false, 0f, 2f, font, ref y);
            CreateUiText("已婚夫妻每天独立检定。无婚姻时随机配对，每人每天最多参与一次。", settingsUiPanel.transform, font, new Vector2(18f, 558f), new Vector2(550f, 28f), 14, TextAnchor.MiddleLeft);
            CreateUiButton("Restore defaults", settingsUiPanel.transform, font, new Vector2(18f, 590f), new Vector2(250f, 42f), delegate { RestoreDefaultSettings(); RefreshSettingsUi(); });
            CreateUiText("Settings apply immediately and are saved.", settingsUiPanel.transform, font, new Vector2(285f, 590f), new Vector2(275f, 42f), 14, TextAnchor.MiddleLeft);
            RefreshSettingsUi();
        }

        private void AddIntUiSetting(string label, string key, ConfigEntry<int> entry, int step, int min, int max, Font font, ref float y)
        {
            Text value = CreateUiText(String.Empty, settingsUiPanel.transform, font, new Vector2(420f, y + 2f), new Vector2(64f, 36f), 16, TextAnchor.MiddleCenter);
            settingsUiValues[key] = value;
            CreateUiText(label, settingsUiPanel.transform, font, new Vector2(18f, y + 2f), new Vector2(330f, 36f), 15, TextAnchor.MiddleLeft);
            CreateUiButton("−", settingsUiPanel.transform, font, new Vector2(364f, y), new Vector2(44f, 36f), delegate
            {
                int lower = key == "maxPregAge" ? MinimumFemalePregnancyAge.Value : min;
                SetConfigValue(entry, Mathf.Clamp(entry.Value - step, lower, max));
                RefreshSettingsUi();
            });
            CreateUiButton("+", settingsUiPanel.transform, font, new Vector2(492f, y), new Vector2(44f, 36f), delegate
            {
                int upper = key == "minPregAge" ? MaximumFemalePregnancyAge.Value : max;
                SetConfigValue(entry, Mathf.Clamp(entry.Value + step, min, upper));
                RefreshSettingsUi();
            });
            y += 50f;
        }

        private void AddFloatUiSetting(string label, string key, ConfigEntry<float> entry, float step, bool percent, float min, float max, Font font, ref float y)
        {
            Text value = CreateUiText(String.Empty, settingsUiPanel.transform, font, new Vector2(420f, y + 2f), new Vector2(64f, 36f), 16, TextAnchor.MiddleCenter);
            settingsUiValues[key] = value;
            CreateUiText(label, settingsUiPanel.transform, font, new Vector2(18f, y + 2f), new Vector2(330f, 36f), 15, TextAnchor.MiddleLeft);
            CreateUiButton("−", settingsUiPanel.transform, font, new Vector2(364f, y), new Vector2(44f, 36f), delegate { SetConfigValue(entry, Mathf.Clamp(entry.Value - step, min, max)); RefreshSettingsUi(); });
            CreateUiButton("+", settingsUiPanel.transform, font, new Vector2(492f, y), new Vector2(44f, 36f), delegate { SetConfigValue(entry, Mathf.Clamp(entry.Value + step, min, max)); RefreshSettingsUi(); });
            y += 50f;
        }

        private void RefreshSettingsUi()
        {
            if (enabledUiText != null) enabledUiText.text = "Natural reproduction: " + (GameplayEnabled ? "ON" : "OFF");
            SetSettingsUiValue("marriedChance", (DailyConceptionChance.Value * 100f).ToString("0.##") + "%");
            SetSettingsUiValue("unpairedChance", (UnpairedDailyConceptionChance.Value * 100f).ToString("0.##") + "%");
            SetSettingsUiValue("gestation", GestationDays.Value.ToString());
            SetSettingsUiValue("fatherAge", MinimumParentAge.Value.ToString());
            SetSettingsUiValue("minPregAge", MinimumFemalePregnancyAge.Value.ToString());
            SetSettingsUiValue("maxPregAge", MaximumFemalePregnancyAge.Value.ToString());
            SetSettingsUiValue("affection", MinimumConceptionAffection.Value.ToString("0.##"));
            SetSettingsUiValue("population", PopulationCap.Value.ToString());
            SetSettingsUiValue("weight", PregnancyWeightIncrease.Value.ToString("0.##"));
        }

        private void SetSettingsUiValue(string key, string value)
        {
            Text text;
            if (settingsUiValues.TryGetValue(key, out text) && text != null) text.text = value;
        }

        private void OnDestroy()
        {
#if !REPRODUCTION_TEST
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnControlsSceneLoaded;
            if (controlsHost != null) Destroy(controlsHost);
#endif
            ClearFamilyVisuals();
            Canvas.willRenderCanvases -= InitializeUiFromRenderedMenu;
            if (harmony != null) harmony.UnpatchSelf();
            if (uiRoot != null) UnityEngine.Object.Destroy(uiRoot);
            if (Instance == this) Instance = null;
        }

        private void SetConfigValue<T>(ConfigEntry<T> entry, T value)
        {
            entry.Value = value;
            Config.Save();
        }

        private void RestoreDefaultSettings()
        {
            SetConfigValue(DailyConceptionChance, DefaultConceptionChance);
            SetConfigValue(UnpairedDailyConceptionChance, DefaultConceptionChance);
            SetConfigValue(GestationDays, 30);
            SetConfigValue(PreventConceptionWhileNursing, true);
            SetConfigValue(MinimumParentAge, 16);
            SetConfigValue(MaximumFatherAge, 60);
            SetConfigValue(MinimumFemalePregnancyAge, 16);
            SetConfigValue(MaximumFemalePregnancyAge, 45);
            SetConfigValue(MinimumConceptionAffection, 80f);
            SetConfigValue(PopulationCap, 30);
            SetConfigValue(PregnancyWeightIncrease, 0.15f);
        }

        private string GetWorkerDisplayNameById(string id)
        {
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            if (manager == null || String.IsNullOrEmpty(id)) return "(none)";
            object worker = FindWorkerById(GetWorkers(manager), id);
            if (worker == null) return "(not in this settlement)";
            MethodInfo getName = AccessTools.Method(worker.GetType(), "GetFullName");
            return getName == null ? id : Convert.ToString(getName.Invoke(worker, null));
        }

        private void MarrySelectedWorkers()
        {
            if (!GameplayEnabled) return;
            RuntimeEffectRegistry.EnsureRegistered();
            if (String.IsNullOrEmpty(selectedPartnerA) || String.IsNullOrEmpty(selectedPartnerB) || selectedPartnerA == selectedPartnerB) return;
            SaveState state;
            string path;
            string save;
            if (!TryLoadState(out state, out path, out save)) return;
            if (!String.IsNullOrEmpty(GetActiveSpouseId(state, selectedPartnerA)) || !String.IsNullOrEmpty(GetActiveSpouseId(state, selectedPartnerB))) return;
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            if (manager == null) return;
            IList<object> workers = GetWorkers(manager);
            object first = FindWorkerById(workers, selectedPartnerA);
            object second = FindWorkerById(workers, selectedPartnerB);
            ParentCandidate a = MakeCandidate(first);
            ParentCandidate b = MakeCandidate(second);
            if (a == null || b == null || a.Age < Math.Max(18, MinimumParentAge.Value) || b.Age < Math.Max(18, MinimumParentAge.Value)) return;

            ClearDivorceMood(state, first, selectedPartnerA, selectedPartnerB);
            ClearDivorceMood(state, second, selectedPartnerB, selectedPartnerA);
            state.Relationships.Add(new Relationship { PersonA = selectedPartnerA, PersonB = selectedPartnerB });
            float firstAffection = GetAffectionTowards(first, second);
            float secondAffection = GetAffectionTowards(second, first);
            LogMarriage(first, firstAffection, GetWorkerDisplayNameById(selectedPartnerB));
            LogMarriage(second, secondAffection, GetWorkerDisplayNameById(selectedPartnerA));
            RecordMarriageAfterBirth(state, first, second);
            int marriageDay = GetCurrentGameDay(state.LastProcessedDay);
            ApplyMarriageMood(state, first, selectedPartnerA, firstAffection, marriageDay);
            ApplyMarriageMood(state, second, selectedPartnerB, secondAffection, marriageDay);
            SaveStateFile(path, state);
            Logger.LogInfo("A marriage ceremony was held for " + GetWorkerDisplayNameById(selectedPartnerA) + " and " + GetWorkerDisplayNameById(selectedPartnerB) + ".");
        }

        private void DivorceSelectedWorker()
        {
            if (!GameplayEnabled) return;
            RuntimeEffectRegistry.EnsureRegistered();
            if (String.IsNullOrEmpty(selectedPartnerA)) return;
            SaveState state;
            string path;
            string save;
            if (!TryLoadState(out state, out path, out save)) return;
            string spouseId = GetActiveSpouseId(state, selectedPartnerA);
            if (String.IsNullOrEmpty(spouseId)) return;
            foreach (Relationship relationship in state.Relationships)
                if (!relationship.Ended && (relationship.PersonA == selectedPartnerA || relationship.PersonB == selectedPartnerA))
                {
                    relationship.Ended = true;
                    relationship.EndReason = "divorce";
                    break;
                }
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            IList<object> workers = manager == null ? new List<object>() : GetWorkers(manager);
            int day = GetCurrentGameDay(state.LastProcessedDay);
            AddMoodEvent(state, selectedPartnerA, "VG_DivorceGrief", day, 5, spouseId);
            AddMoodEvent(state, spouseId, "VG_DivorceGrief", day, 5, selectedPartnerA);
            StartWorkerEffect(FindWorkerById(workers, selectedPartnerA), "VG_DivorceGrief");
            StartWorkerEffect(FindWorkerById(workers, spouseId), "VG_DivorceGrief");
            SaveStateFile(path, state);
        }

        internal bool GameplayEnabled
        {
            get
            {
#if REPRODUCTION_TEST
                return EnabledSetting != null && EnabledSetting.Value;
#else
                return settlementEnabled;
#endif
            }
        }

        internal void OnGameDay(long day)
        {
            if (!GameplayEnabled) return;
#if !REPRODUCTION_TEST
            if (runtimeState != null && day <= runtimeState.LastProcessedDay) return;
#endif

            SaveState state;
            string statePath;
            string savePath;
            if (!TryLoadState(out state, out statePath, out savePath)) return;
            if (!String.Equals(activeSavePath, savePath, StringComparison.OrdinalIgnoreCase))
            {
                pregnantIds.Clear();
                activeSavePath = savePath;
            }
            if (day <= state.LastProcessedDay) return;

            if (!RuntimeEffectRegistry.EnsureRegistered() && registeredEffectsLogged.Add("repository"))
                Logger.LogWarning("The game's effector repository is not ready yet; family and pregnancy effects will retry on the next game day.");

            state.LastProcessedDay = (int)Math.Min(day, int.MaxValue);
            SaveStateFile(statePath, state);

            object workerManager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            if (workerManager == null) return;

            IList<object> workers = GetWorkers(workerManager);
            RunFeature("UpdateAcceleratedAging", () => UpdateAcceleratedAging(state, workers));
            ProcessDuePregnancies(state, statePath, workers);

            workers = GetWorkers(workerManager);
            RefreshPregnantIds(state);
            RunFeature("ApplyPregnancyWeights", () => ApplyPregnancyWeights(state, workers));
            RunFeature("ApplyPregnancyCombatEffects", () => ApplyPregnancyCombatEffects(state, workers));
            RunFeature("ApplyRelationshipEffects", () => ApplyRelationshipEffects(state, workers));
#if !REPRODUCTION_TEST
            RunFeature("Family visuals", () => UpdateFamilyVisuals(state, workers));
#endif
            RunFeature("Mood events", () => ApplyMoodEvents(state, workers, (int)Math.Min(day, int.MaxValue)));
            SaveStateFile(statePath, state);
            int populationIncludingPregnancies = workers.Count + CountPendingPregnancies(state);
            if (populationIncludingPregnancies >= PopulationCap.Value) return;

            List<ParentCandidate> eligibleFemales = new List<ParentCandidate>();
            List<ParentCandidate> eligibleMales = new List<ParentCandidate>();
            HashSet<string> pregnantFemales = new HashSet<string>(StringComparer.Ordinal);
            foreach (Pregnancy pregnancy in state.Pregnancies)
                if (!String.IsNullOrEmpty(pregnancy.MotherId)) pregnantFemales.Add(pregnancy.MotherId);

            foreach (object worker in workers)
            {
                ParentCandidate candidate = MakeCandidate(worker);
                if (candidate == null) continue;
                if (candidate.BodyType == "Female" && candidate.Age >= Math.Max(14, MinimumFemalePregnancyAge.Value) &&
                    candidate.Age <= MaximumFemalePregnancyAge.Value && !pregnantFemales.Contains(candidate.Id) &&
                    (!PreventConceptionWhileNursing.Value || !nursingMotherIds.Contains(candidate.Id))) eligibleFemales.Add(candidate);
                if (candidate.BodyType == "Male" && candidate.Age >= Math.Max(14, MinimumParentAge.Value) &&
                    candidate.Age <= MaximumFatherAge.Value) eligibleMales.Add(candidate);
            }

            if (eligibleFemales.Count == 0 || eligibleMales.Count == 0) return;
            List<ParentPair> compatiblePairs = new List<ParentPair>();
            bool onlySpouses = state.Relationships.Exists(relationship => !relationship.Ended);
            foreach (ParentCandidate candidate in eligibleFemales)
            {
                string candidateSpouseId = GetActiveSpouseId(state, candidate.Id);
                if (!String.IsNullOrEmpty(candidateSpouseId))
                {
                    foreach (ParentCandidate male in eligibleMales)
                    {
                        if (!String.Equals(male.Id, candidateSpouseId, StringComparison.Ordinal)) continue;
                        if (HasRequiredMutualAffection(FindWorkerById(workers, candidate.Id), FindWorkerById(workers, male.Id)))
                            compatiblePairs.Add(new ParentPair { Mother = candidate, Father = male });
                        break;
                    }
                    continue;
                }

                if (onlySpouses) continue;
                foreach (ParentCandidate male in eligibleMales)
                {
                    if (!String.IsNullOrEmpty(GetActiveSpouseId(state, male.Id))) continue;
                    if (HasRequiredMutualAffection(FindWorkerById(workers, candidate.Id), FindWorkerById(workers, male.Id)))
                        compatiblePairs.Add(new ParentPair { Mother = candidate, Father = male });
                }
            }
            if (compatiblePairs.Count == 0) return;
            float conceptionChance = ClampChance(onlySpouses ? DailyConceptionChance.Value : UnpairedDailyConceptionChance.Value);
            int remainingSlots = PopulationCap.Value - populationIncludingPregnancies;
            int slotsBeforeRolls = remainingSlots;
            var pairedToday = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < compatiblePairs.Count && remainingSlots > 0; i++)
            {
                // Visit each edge at most once in random order. Removing both endpoints
                // after a draw is equivalent to skipping all later edges that touch them.
                int index = Random.Next(i, compatiblePairs.Count);
                ParentPair pair = compatiblePairs[index];
                compatiblePairs[index] = compatiblePairs[i];
                if (!onlySpouses)
                {
                    if (pairedToday.Contains(pair.Mother.Id) || pairedToday.Contains(pair.Father.Id)) continue;
                    pairedToday.Add(pair.Mother.Id);
                    pairedToday.Add(pair.Father.Id);
                }
                if (Random.NextDouble() >= conceptionChance) continue;
                RecordPregnancy(state, workers, pair, day);
                remainingSlots--;
            }
            if (remainingSlots == slotsBeforeRolls) return;
            SaveStateFile(statePath, state);
            RunFeature("ApplyPregnancyWeights", () => ApplyPregnancyWeights(state, workers));
            RunFeature("ApplyPregnancyCombatEffects", () => ApplyPregnancyCombatEffects(state, workers));
        }

        private void RecordPregnancy(SaveState state, IList<object> workers, ParentPair pair, long day)
        {
            ParentCandidate mother = pair.Mother;
            ParentCandidate father = pair.Father;
            Pregnancy newPregnancy = new Pregnancy
            {
                MotherId = mother.Id,
                FatherId = father.Id,
                MotherName = GetWorkerDisplayNameById(mother.Id),
                FatherName = GetWorkerDisplayNameById(father.Id),
                FamilyName = mother.LastName,
                BeganDay = day,
                LatePregnancyDay = (int)Math.Min(day + (Math.Max(1L, GestationDays.Value) + 1) / 2, int.MaxValue),
                DueDay = (int)Math.Min(day + Math.Max(1, GestationDays.Value), int.MaxValue),
                OriginalMotherWeightCoefficient = mother.WeightCoefficient,
                HasOriginalMotherWeightCoefficient = mother.HasWeightCoefficient,
                Status = "pending"
            };
            newPregnancy.InheritedSkinColor = ChooseParentColor(workers, newPregnancy, "Skin");
            newPregnancy.InheritedHairColor = ChooseParentColor(workers, newPregnancy, "Hair");
            state.Pregnancies.Add(newPregnancy);
            pregnantIds.Add(mother.Id);
            Logger.LogInfo("A new pregnancy was recorded; due on in-game day " + newPregnancy.DueDay + ".");
        }

        private void ProcessDuePregnancies(SaveState state, string statePath, IList<object> workers)
        {
            for (int i = 0; i < state.Pregnancies.Count; i++)
            {
                Pregnancy pregnancy = state.Pregnancies[i];
                if (pregnancy.DueDay > state.LastProcessedDay) continue;
                if (pregnancy.Status == "processing")
                {
                    if (!String.IsNullOrEmpty(pregnancy.ChildId) && FindWorkerById(workers, pregnancy.ChildId) != null)
                    {
                        RestoreMotherWeight(pregnancy, workers);
                        EndWorkerEffect(FindWorkerById(workers, pregnancy.MotherId), "VG_PregnancyCombat");
                        pregnantIds.Remove(pregnancy.MotherId);
                        RecordBirthForParents(state, pregnancy, workers);
                        state.Pregnancies.RemoveAt(i--);
                        SaveStateFile(statePath, state);
                        continue;
                    }
                    pregnancy.Status = "pending";
                    pregnancy.ChildId = String.Empty;
                    SaveStateFile(statePath, state);
                }
                if (workers.Count + CountPendingPregnancies(state) > PopulationCap.Value) return;

                pregnancy.Status = "processing";
                SaveStateFile(statePath, state);
                try
                {
                    object createdWorker = CreateSettler(pregnancy, workers, delegate(string childId)
                    {
                        pregnancy.ChildId = childId;
                        SaveStateFile(statePath, state);
                    });
                    workers.Add(createdWorker);
                    RestoreMotherWeight(pregnancy, workers);
                    EndWorkerEffect(FindWorkerById(workers, pregnancy.MotherId), "VG_PregnancyCombat");
                    pregnantIds.Remove(pregnancy.MotherId);
                    RecordBirthForParents(state, pregnancy, workers);
                    state.Pregnancies.RemoveAt(i);
                    i--;
                    SaveStateFile(statePath, state);
                    Logger.LogInfo("A one-year-old settler joined the village after a completed pregnancy. ID: " + pregnancy.ChildId);
                }
                catch (Exception exception)
                {
                    pregnancy.Status = "pending";
                    pregnancy.ChildId = String.Empty;
                    SaveStateFile(statePath, state);
                    Logger.LogError("Could not create the settler; the pregnancy will retry on a later game day: " + exception);
                    return;
                }
            }
        }

        private object CreateSettler(Pregnancy pregnancy, IList<object> workers, Action<string> beforeSpawn)
        {
            Type generatorType = AccessTools.TypeByName("NSMedieval.WorkerGenerator");
            Type controllerType = AccessTools.TypeByName("NSMedieval.WorkerController");
            if (generatorType == null || controllerType == null) throw new InvalidOperationException("Game worker types were not found.");

            object generator = FindSingletonOrSceneObject(generatorType.FullName);
            object controller = FindSingletonOrSceneObject(controllerType.FullName);
            if (generator == null || controller == null) throw new InvalidOperationException("Worker generator or controller is unavailable.");

            Type bodyTypeEnum = AccessTools.TypeByName("NSMedieval.BodyType");
            Type pairType = AccessTools.TypeByName("NSMedieval.Model.SerializableIdValuePair");
            if (bodyTypeEnum == null || pairType == null) throw new InvalidOperationException("Worker generation types were not found.");

            string bodyTypeName = Random.Next(2) == 0 ? "Male" : "Female";
            object bodyType = Enum.Parse(bodyTypeEnum, bodyTypeName);
            Type listType = typeof(List<>).MakeGenericType(pairType);
            object constraints = Activator.CreateInstance(listType);
            MethodInfo generate = null;
            foreach (MethodInfo method in generatorType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                ParameterInfo[] parameters = method.GetParameters();
                if (method.Name == "GenerateWorker" && parameters.Length == 2 && parameters[0].ParameterType == bodyTypeEnum)
                {
                    generate = method;
                    break;
                }
            }
            if (generate == null) throw new MissingMethodException(generatorType.FullName, "GenerateWorker(BodyType, List<SerializableIdValuePair>)");

            object child = generate.Invoke(generator, new object[] { bodyType, constraints });
            if (child == null) throw new InvalidOperationException("WorkerGenerator returned no settler.");

            SetNewbornAge(child);
            ClearYoungChildFacialHair(child);
            ApplyInheritedColors(child, pregnancy, workers);
            LogBirthParents(child, pregnancy, workers);

            string childId = GetStableWorkerId(child);
            if (String.IsNullOrEmpty(childId)) throw new InvalidOperationException("Generated settler has no stable identifier.");

            if (!String.IsNullOrEmpty(pregnancy.FamilyName))
            {
                MethodInfo getCharacterInfo = AccessTools.Method(child.GetType(), "GetCharacterInfo");
                object characterInfo = getCharacterInfo == null ? null : getCharacterInfo.Invoke(child, null);
                MethodInfo setLastName = characterInfo == null ? null : AccessTools.Method(characterInfo.GetType(), "SetLastName");
                if (setLastName != null) setLastName.Invoke(characterInfo, new object[] { pregnancy.FamilyName });
            }

            MethodInfo createWorker = AccessTools.Method(controllerType, "CreateWorker", new[] { child.GetType() });
            if (createWorker == null) createWorker = AccessTools.Method(controllerType, "CreateWorker");
            if (createWorker == null) throw new MissingMethodException(controllerType.FullName, "CreateWorker");
            beforeSpawn(childId);
            createWorker.Invoke(controller, new[] { child });
            SetNewbornAge(child);
            return child;
        }

        private static object GetPhysicalLook(object worker)
        {
            object info = GetCharacterInfo(worker);
            return info == null ? null : AccessTools.Property(info.GetType(), "PhysicalLook")?.GetValue(info);
        }

        private static void ClearYoungChildFacialHair(object worker)
        {
            object look = GetPhysicalLook(worker);
            if (look == null) return;
            AccessTools.Method(look.GetType(), "SetBeardType", new[] { typeof(string) })?.Invoke(look, new object[] { String.Empty });
            AccessTools.Method(look.GetType(), "SetMoustacheType", new[] { typeof(string) })?.Invoke(look, new object[] { String.Empty });
        }

        private static string ReadColor(object look, string part)
        {
            return look == null ? null : AccessTools.Method(look.GetType(), "Get" + part + "Color", Type.EmptyTypes)
                ?.Invoke(look, null) as string;
        }

        private string ChooseParentColor(IList<object> workers, Pregnancy pregnancy, string part)
        {
            string mother = ReadColor(GetPhysicalLook(FindWorkerById(workers, pregnancy.MotherId)), part);
            string father = ReadColor(GetPhysicalLook(FindWorkerById(workers, pregnancy.FatherId)), part);
            if (String.IsNullOrEmpty(mother)) return father;
            if (String.IsNullOrEmpty(father)) return mother;
            return Random.Next(2) == 0 ? mother : father;
        }

        private void ApplyInheritedColors(object child, Pregnancy pregnancy, IList<object> workers)
        {
            object look = GetPhysicalLook(child);
            if (look == null) return;
            ApplyInheritedColor(look, "Skin", pregnancy.InheritedSkinColor, pregnancy, workers);
            ApplyInheritedColor(look, "Hair", pregnancy.InheritedHairColor, pregnancy, workers);
        }

        private void ApplyInheritedColor(object look, string part, string recordedColor, Pregnancy pregnancy, IList<object> workers)
        {
            string color = String.IsNullOrEmpty(recordedColor) ? ChooseParentColor(workers, pregnancy, part) : recordedColor;
            if (!String.IsNullOrEmpty(color))
                AccessTools.Method(look.GetType(), "Set" + part + "Color", new[] { typeof(string) })?.Invoke(look, new object[] { color });
        }

        private static void SetNewbornAge(object child)
        {
            SetChildAge(child, 1);
            object info = AccessTools.Method(child.GetType(), "GetInfo")?.Invoke(child, null);
            if (info != null) AccessTools.Field(info.GetType(), "birthday")?.SetValue(info, NSMedieval.WorldDate.Current.DayOfYear);
        }

        private static void SetChildAge(object child, int expectedAge)
        {
            Type childType = child.GetType();
            MethodInfo setAge = AccessTools.Method(childType, "SetAge", new[] { typeof(int) });
            object info = AccessTools.Method(childType, "GetInfo")?.Invoke(child, null);
            PropertyInfo age = info == null ? null : AccessTools.Property(info.GetType(), "Age");
            if (setAge == null || age == null)
                throw new InvalidOperationException("The generated settler's age could not be set.");
            setAge.Invoke(child, new object[] { expectedAge });
            if (Convert.ToInt32(age.GetValue(info)) != expectedAge)
            {
                // The character generator clamps ages to its adult range.
                AccessTools.Field(info.GetType(), "age")?.SetValue(info, expectedAge);
            }
            if (Convert.ToInt32(age.GetValue(info)) != expectedAge)
                throw new InvalidOperationException("The game did not accept child age " + expectedAge + ".");
        }

        private void ApplyMarriageMood(SaveState state, object worker, string workerId, float affection, int day)
        {
            // A new wedding replaces any remaining mood from an earlier wedding.
            string[] effects = { "VG_MarriageJoy", "VG_MarriageWarmth", "VG_MarriageUnease" };
            foreach (string effect in effects)
            {
                EndWorkerEffect(worker, effect);
                state.MoodEvents.RemoveAll(item => item.TargetId == workerId && item.EffectId == effect);
            }
            if (affection == Single.MinValue || Single.IsNaN(affection)) return;
            string chosen = affection >= 80f ? "VG_MarriageJoy" :
                affection >= 40f ? "VG_MarriageWarmth" : affection < 0f ? "VG_MarriageUnease" : null;
            if (chosen == null) return;
            AddMoodEvent(state, workerId, chosen, day, 1);
            StartWorkerEffect(worker, chosen);
        }

        private void LogMarriage(object worker, float affection, string spouseName)
        {
            string description;
            if (affection == Single.MinValue || Single.IsNaN(affection))
                description = "举行了婚礼。";
            else if (affection >= 80f)
                description = "怀着深厚的感情举行了婚礼。";
            else if (affection >= 40f)
                description = "带着对彼此的好感举行了婚礼。";
            else if (affection >= 0f)
                description = "举行了婚礼，今后将共同生活。";
            else
                description = "尽管关系不佳，还是举行了婚礼。";
            try
            {
                Type utils = AccessTools.TypeByName("NSMedieval.UI.Utils.LifeEventUtils");
                MethodInfo makeEntry = utils == null ? null : AccessTools.Method(utils, "GetMiscLog", new[] { typeof(string) });
                if (makeEntry == null) throw new MissingMethodException("LifeEventUtils.GetMiscLog");
                MethodInfo log = AccessTools.Method(worker.GetType(), "LogLifeEvent", new[] { makeEntry.ReturnType });
                if (log == null) throw new MissingMethodException("CreatureBase.LogLifeEvent");
                log.Invoke(worker, new[] { makeEntry.Invoke(null, new object[] { "与" + spouseName + description }) });
            }
            catch (Exception exception)
            {
                Logger.LogWarning("Could not write marriage life log: " + exception.GetBaseException().Message);
            }
        }

        private void RecordBirthForParents(SaveState state, Pregnancy pregnancy, IList<object> workers)
        {
            bool newLink = AddFamilyLink(state, pregnancy.MotherId, pregnancy.FatherId, pregnancy.ChildId);
            var child = FindWorkerById(workers, pregnancy.ChildId) as NSMedieval.State.HumanoidInstance;
            string childName = GetBirthParentName(null, pregnancy.ChildId, workers);
            bool canSuggestMarriage = newLink && pregnancy.MotherId != pregnancy.FatherId &&
                !String.IsNullOrEmpty(pregnancy.FatherId) &&
                !state.HandledLosses.Contains(pregnancy.MotherId) && !state.HandledLosses.Contains(pregnancy.FatherId) &&
                String.IsNullOrEmpty(GetActiveSpouseId(state, pregnancy.MotherId)) &&
                String.IsNullOrEmpty(GetActiveSpouseId(state, pregnancy.FatherId));
            if (newLink)
            {
                if (canSuggestMarriage)
                    state.FamilyLinks[state.FamilyLinks.Count - 1].AwaitingParentsMarriage = true;
                RewardParentsMarriageAffection(state, pregnancy, workers);
                RecordVillageBirth(childName, pregnancy, workers);
            }
            foreach (string parentId in new[] { pregnancy.MotherId, pregnancy.FatherId })
            {
                if (String.IsNullOrEmpty(parentId)) continue;
                AddMoodEvent(state, parentId, "VG_ChildBornJoy", state.LastProcessedDay, 3);
                var parent = FindWorkerById(workers, parentId) as NSMedieval.State.HumanoidInstance;
                if (parent == null) continue;
                if (child != null)
                {
                    SeedParentChildAffection(parent, child);
                    SeedParentChildAffection(child, parent);
                }
                WriteBirthLifeEvent(parent, "孩子「" + childName + "」出生了。");
                if (canSuggestMarriage)
                    WriteBirthLifeEvent(parent, "孩子平安出生，亲友送来祝福。两位父母尚未婚配，要不要在家庭菜单为他们安排婚礼？");
                try
                {
                    StartWorkerEffect(parent, "VG_ChildBornJoy");
                    if (parent.Stats == null || !parent.Stats.IsEffectorActive("VG_ChildBornJoy"))
                        Logger.LogWarning("Birth joy was not active for parent " + parentId + "; the saved mood event can be retried.");
                }
                catch (Exception exception)
                {
                    Logger.LogWarning("Could not apply birth joy for parent " + parentId + ": " + exception.GetBaseException().Message);
                }
            }
        }

        private void RecordMarriageAfterBirth(SaveState state, object first, object second)
        {
            bool hasSharedChildBeforeMarriage = false;
            foreach (FamilyLink link in state.FamilyLinks)
            {
                if (!link.AwaitingParentsMarriage || !link.ParentIds.Contains(selectedPartnerA) ||
                    !link.ParentIds.Contains(selectedPartnerB)) continue;
                link.AwaitingParentsMarriage = false;
                hasSharedChildBeforeMarriage = true;
            }
            if (!hasSharedChildBeforeMarriage) return;
            const string entry = "孩子出生后，两位父母举行了婚礼。亲友前来祝福，愿他们一家平安。";
            WriteBirthLifeEvent(first, entry);
            WriteBirthLifeEvent(second, entry);
        }

        private void RewardParentsMarriageAffection(SaveState state, Pregnancy pregnancy, IList<object> workers)
        {
            if (String.IsNullOrEmpty(pregnancy.FatherId) ||
                GetActiveSpouseId(state, pregnancy.MotherId) != pregnancy.FatherId) return;
            var mother = FindWorkerById(workers, pregnancy.MotherId) as NSMedieval.State.HumanoidInstance;
            var father = FindWorkerById(workers, pregnancy.FatherId) as NSMedieval.State.HumanoidInstance;
            if (mother?.AffectionDictionary == null || father?.AffectionDictionary == null) return;
            mother.AffectionDictionary.TryGetValue(father.UniqueId, out float towardFather);
            father.AffectionDictionary.TryGetValue(mother.UniqueId, out float towardMother);
            mother.AffectionDictionary[father.UniqueId] = towardFather + 20f;
            father.AffectionDictionary[mother.UniqueId] = towardMother + 20f;
        }

        private static void SeedParentChildAffection(NSMedieval.State.HumanoidInstance from, NSMedieval.State.HumanoidInstance to)
        {
            var affection = from.AffectionDictionary;
            if (affection == null) return;
            if (!affection.TryGetValue(to.UniqueId, out float value) || value < 50f)
                affection[to.UniqueId] = 50f;
        }

        private void LogBirthParents(object child, Pregnancy pregnancy, IList<object> workers)
        {
            string mother = GetBirthParentName(pregnancy.MotherName, pregnancy.MotherId, workers);
            string father = GetBirthParentName(pregnancy.FatherName, pregnancy.FatherId, workers);
            WriteBirthLifeEvent(child, "出生。母亲：" + mother + "。父亲：" + father + "。");
        }

        private void WriteBirthLifeEvent(object worker, string entry)
        {
            try
            {
                Type utils = AccessTools.TypeByName("NSMedieval.UI.Utils.LifeEventUtils");
                MethodInfo makeEntry = utils == null ? null : AccessTools.Method(utils, "GetMiscLog", new[] { typeof(string) });
                if (makeEntry == null) throw new MissingMethodException("LifeEventUtils.GetMiscLog");
                MethodInfo log = AccessTools.Method(worker.GetType(), "LogLifeEvent", new[] { makeEntry.ReturnType });
                if (log == null) throw new MissingMethodException("CreatureBase.LogLifeEvent");
                log.Invoke(worker, new[] { makeEntry.Invoke(null, new object[] { entry }) });
            }
            catch (Exception exception)
            {
                Logger.LogWarning("Could not write birth entry to the life log: " + exception.GetBaseException().Message);
            }
        }

        private string GetBirthParentName(string recordedName, string id, IList<object> workers)
        {
            if (!String.IsNullOrEmpty(recordedName)) return recordedName;
            object worker = String.IsNullOrEmpty(id) ? null : FindWorkerById(workers, id);
            string name = worker == null ? null : Convert.ToString(
                AccessTools.Method(worker.GetType(), "GetFullName")?.Invoke(worker, null));
            if (!String.IsNullOrEmpty(name)) return name;
            return String.IsNullOrEmpty(id) ? "未知" : "未知（村民编号 " + id + "）";
        }

        internal static string GetStableWorkerId(object worker)
        {
            if (worker == null) return String.Empty;
            object id = AccessTools.Property(worker.GetType(), "UniqueId")?.GetValue(worker);
            // Starting settlers can have negative unique IDs; they are valid game identities too.
            return id is int value ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : String.Empty;
        }

        private object FindWorkerById(IList<object> workers, string id)
        {
            foreach (object worker in workers)
            {
                if (String.Equals(GetStableWorkerId(worker), id, StringComparison.Ordinal))
                    return worker;
            }
            return null;
        }

        private void ApplyPregnancyWeights(SaveState state, IList<object> workers)
        {
            float increase = PregnancyWeightIncrease == null ? 0.15f : PregnancyWeightIncrease.Value;
            foreach (Pregnancy pregnancy in state.Pregnancies)
            {
                if (!pregnancy.HasOriginalMotherWeightCoefficient) continue;
                object mother = FindWorkerById(workers, pregnancy.MotherId);
                object character = GetCharacterInfo(mother);
                FieldInfo coefficient = character == null ? null : AccessTools.Field(character.GetType(), "weightCoefficient");
                if (coefficient == null) continue;
                try
                {
                    // Set an absolute target so reloads never stack the pregnancy increase.
                    coefficient.SetValue(character, pregnancy.OriginalMotherWeightCoefficient + increase);
                }
                catch (Exception exception)
                {
                    Logger.LogWarning("Could not apply pregnancy weight to " + pregnancy.MotherId + ": " + exception.Message);
                }
            }
        }

        private void RestoreMotherWeight(Pregnancy pregnancy, IList<object> workers)
        {
            if (pregnancy == null || !pregnancy.HasOriginalMotherWeightCoefficient) return;
            object mother = FindWorkerById(workers, pregnancy.MotherId);
            object character = GetCharacterInfo(mother);
            FieldInfo coefficient = character == null ? null : AccessTools.Field(character.GetType(), "weightCoefficient");
            if (coefficient == null) return;
            try { coefficient.SetValue(character, pregnancy.OriginalMotherWeightCoefficient); }
            catch (Exception exception) { Logger.LogWarning("Could not restore pregnancy weight for " + pregnancy.MotherId + ": " + exception.Message); }
        }

        private void RefreshPregnantIds(SaveState state)
        {
            pregnantIds.Clear();
            foreach (Pregnancy pregnancy in state.Pregnancies)
                if (!String.IsNullOrEmpty(pregnancy.MotherId)) pregnantIds.Add(pregnancy.MotherId);
        }

        internal bool HasActivePregnancies => GameplayEnabled && pregnantIds.Count > 0;

        internal float GetPregnancyDamageMultiplier(string id)
        {
            if (!HasActivePregnancies || !pregnantIds.Contains(id) || runtimeState == null) return 1f;
            foreach (Pregnancy pregnancy in runtimeState.Pregnancies)
            {
                if (pregnancy.MotherId != id) continue;
                // Older saves only recorded the due day. Estimate their halfway point from the configured duration.
                long midpoint = pregnancy.LatePregnancyDay ?? (pregnancy.DueDay - Math.Max(1, GestationDays.Value) / 2);
                return NSMedieval.WorldDate.Current.DaysTotal >= midpoint ? 0.5f : 0.9f;
            }
            return 1f;
        }

        internal void OnGameLoaded()
        {
            if (!GameplayEnabled) return;
            SaveState state;
            string statePath;
            string savePath;
            if (!TryLoadState(out state, out statePath, out savePath)) return;
            activeSavePath = savePath;
            RefreshPregnantIds(state);
            if (!RuntimeEffectRegistry.EnsureRegistered() && registeredEffectsLogged.Add("repository"))
                Logger.LogWarning("The game's effector repository is not ready after load; effects will be restored on the next game day.");
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            if (manager == null) return;
            IList<object> workers = GetWorkers(manager);
            RunFeature("UpdateAcceleratedAging", () => UpdateAcceleratedAging(state, workers));
            RunFeature("ApplyPregnancyWeights", () => ApplyPregnancyWeights(state, workers));
            RunFeature("ApplyPregnancyCombatEffects", () => ApplyPregnancyCombatEffects(state, workers));
            RunFeature("ApplyRelationshipEffects", () => ApplyRelationshipEffects(state, workers));
#if !REPRODUCTION_TEST
            RunFeature("Family visuals", () => UpdateFamilyVisuals(state, workers));
#endif
            RunFeature("Divorce recovery", () => RecoverLegacyDivorceMood(state, workers));
            RunFeature("Mood events", () => ApplyMoodEvents(state, workers, GetCurrentGameDay(state.LastProcessedDay)));
            SaveStateFile(statePath, state);
            settlementStatus += "，村民 " + workers.Count + "，亲子记录 " + state.FamilyLinks.Count +
                "，孕期记录 " + state.Pregnancies.Count;
            Logger.LogInfo("Family state loaded: " + Path.GetFileName(savePath) + " | " + settlementStatus);
            ReportStartup();
        }

        private static int GetCurrentGameDay(int fallback)
        {
            Type dateType = AccessTools.TypeByName("NSMedieval.WorldDate");
            FieldInfo currentField = dateType == null ? null : AccessTools.Field(dateType, "Current");
            object currentDate = currentField == null ? null : currentField.GetValue(null);
            PropertyInfo daysProperty = currentDate == null ? null : AccessTools.Property(currentDate.GetType(), "DaysTotal");
            return daysProperty == null ? fallback : (int)Math.Min(Convert.ToInt64(daysProperty.GetValue(currentDate, null)), int.MaxValue);
        }

        private void ApplyPregnancyCombatEffects(SaveState state, IList<object> workers)
        {
            foreach (Pregnancy pregnancy in state.Pregnancies)
                StartWorkerEffect(FindWorkerById(workers, pregnancy.MotherId), "VG_PregnancyCombat");
        }

        internal void RestoreAgeAfterDateChange(NSMedieval.State.HumanoidInstance child)
        {
            if (!GameplayEnabled || runtimeState == null || runtimeState.FamilyLinks.Count == 0) return;
            string childId = GetStableWorkerId(child);
            FamilyLink link = runtimeState.FamilyLinks.Find(item => item.ChildId == childId);
            if (link != null) RestoreRecordedChildAge(child, link, child.GetInfo().Age);
        }

        private int RestoreRecordedChildAge(NSMedieval.State.HumanoidInstance child, FamilyLink link, int age)
        {
            if (runtimeState != null && runtimeState.Aging.ContainsKey(link.ChildId)) return age;
            var date = NSMedieval.WorldDate.Current;
            long? birth = link.BirthDay;
            if (!birth.HasValue && link.InfantCareUntilDay > 0)
                birth = link.InfantCareUntilDay - 2L * date.DaysInSeason;
            if (!birth.HasValue || birth.Value > date.DaysTotal || date.DaysInYear <= 0) return age;
            long expectedAge = 1 + (date.DaysTotal - birth.Value) / date.DaysInYear;
            if (expectedAge >= 22 || age == expectedAge) return age;
            try
            {
                SetChildAge(child, (int)expectedAge);
                Logger.LogInfo("Corrected Mod child " + link.ChildId + " age from " + age + " to " + expectedAge + " using its recorded birth day.");
                return (int)expectedAge;
            }
            catch (Exception exception)
            {
                Logger.LogWarning("Could not correct age for child " + link.ChildId + ": " + exception.GetBaseException().Message);
                return age;
            }
        }

        internal bool IsInfantInCare(object worker) => GameplayEnabled && infantsInCare.Contains(worker);

        private void ApplyRelationshipEffects(SaveState state, IList<object> workers)
        {
            infantsInCare.Clear();
            childApprentices.Clear();
            nursingMotherIds.Clear();
            foreach (Relationship relationship in state.Relationships)
            {
                if (relationship.Ended) continue;
                object first = FindWorkerById(workers, relationship.PersonA);
                object second = FindWorkerById(workers, relationship.PersonB);
                if (first == null || second == null) continue;
                float distance = GetDistance(first, second);
                if (distance <= 12f)
                {
                    StartWorkerEffect(first, "VG_PartnerNearbyJoy");
                    StartWorkerEffect(second, "VG_PartnerNearbyJoy");
                }
            }
            var knownMothers = new HashSet<string>(StringComparer.Ordinal);
            foreach (FamilyLink link in state.FamilyLinks)
            {
                // Older family links already stored the mother first.
                string motherId = link.MotherId ?? (link.ParentIds.Count > 0 ? link.ParentIds[0] : null);
                if (!String.IsNullOrEmpty(motherId)) knownMothers.Add(motherId);
                object child = FindWorkerById(workers, link.ChildId);
                if (child == null) continue;
                ParentCandidate candidate = MakeCandidate(child);
                if (candidate != null && candidate.Age < 15) ClearYoungChildFacialHair(child);
                var humanoid = child as NSMedieval.State.HumanoidInstance;
                if (candidate != null && humanoid != null)
                    candidate.Age = RestoreRecordedChildAge(humanoid, link, candidate.Age);
                bool isNursingAge = candidate != null && candidate.Age < 2 && !state.HandledLosses.Contains(link.ChildId);
                if (isNursingAge)
                {
                    if (!String.IsNullOrEmpty(motherId)) nursingMotherIds.Add(motherId);
                    StartWorkerEffect(child, "VG_InfantNutrition");
                }
                else EndWorkerEffect(child, "VG_InfantNutrition");
                bool isChild = candidate != null && candidate.Age < 16;
                bool needsInfantCare = isChild && NSMedieval.WorldDate.Current.DaysTotal < link.InfantCareUntilDay;
                if (needsInfantCare)
                {
                    infantsInCare.Add(child);
                    EndWorkerEffect(child, "VG_ToddlerWork");
                    StartWorkerEffect(child, "VG_InfantCare");
                }
                else
                {
                    if (link.InfantCareUntilDay > 0) EndWorkerEffect(child, "VG_InfantCare");
                    if (candidate != null && candidate.Age < 2) StartWorkerEffect(child, "VG_ToddlerWork");
                    else EndWorkerEffect(child, "VG_ToddlerWork");
                }
                if (isChild && candidate.Age >= 2 && !needsInfantCare)
                    childApprentices[child] = link;
                if (!needsInfantCare && candidate != null && candidate.Age >= 2 && candidate.Age < 10)
                    StartWorkerEffect(child, "VG_ChildWork");
                else EndWorkerEffect(child, "VG_ChildWork");
                bool parentNearby = false;
                if (isChild) StartWorkerEffect(child, "VG_Childhood");
                else EndWorkerEffect(child, "VG_Childhood");
                foreach (string parentId in link.ParentIds)
                {
                    object parent = FindWorkerById(workers, parentId);
                    if (parent == null || GetDistance(parent, child) > 12f) continue;
                    parentNearby = true;
                    StartWorkerEffect(parent, "VG_FamilyNearbyJoy");
                    StartWorkerEffect(child, "VG_FamilyNearbyJoy");
                }
                if (isChild && parentNearby) StartWorkerEffect(child, "VG_ChildFamilyComfort");
                else EndWorkerEffect(child, "VG_ChildFamilyComfort");
            }
            foreach (string motherId in knownMothers)
            {
                object mother = FindWorkerById(workers, motherId);
                if (nursingMotherIds.Contains(motherId)) StartWorkerEffect(mother, "VG_Nursing");
                else EndWorkerEffect(mother, "VG_Nursing");
            }
        }

        private void ClearDivorceMood(SaveState state, object worker, string workerId, string formerSpouseId)
        {
            int removed = state.MoodEvents.RemoveAll(item => item.TargetId == workerId &&
                item.EffectId == "VG_DivorceGrief" && item.RelatedWorkerId == formerSpouseId);
            int day = GetCurrentGameDay(state.LastProcessedDay);
            if (removed > 0 && !state.MoodEvents.Exists(item => item.TargetId == workerId &&
                item.EffectId == "VG_DivorceGrief" && item.EndDay >= day))
                EndWorkerEffect(worker, "VG_DivorceGrief");
        }

        private void RecoverLegacyDivorceMood(SaveState state, IList<object> workers)
        {
            // Old saves used a common mood ID. Leave ambiguous entries alone.
            if (state.HandledLosses.Count != 0) return;
            foreach (Relationship divorce in state.Relationships)
            {
                if (!divorce.Ended || divorce.EndReason != "divorce") continue;
                if (state.Relationships.Exists(other => other != divorce && other.Ended && other.EndReason == "divorce" &&
                    (other.PersonA == divorce.PersonA || other.PersonB == divorce.PersonA ||
                     other.PersonA == divorce.PersonB || other.PersonB == divorce.PersonB))) continue;

                MoodEvent first = state.MoodEvents.Find(item => item.TargetId == divorce.PersonA && item.EffectId == "VG_FamilyGrief");
                MoodEvent second = state.MoodEvents.Find(item => item.TargetId == divorce.PersonB && item.EffectId == "VG_FamilyGrief");
                if (first == null || second == null || first.EndDay != second.EndDay) continue;

                EndWorkerEffect(FindWorkerById(workers, first.TargetId), first.EffectId);
                EndWorkerEffect(FindWorkerById(workers, second.TargetId), second.EffectId);
                if (GetActiveSpouseId(state, first.TargetId) == second.TargetId)
                {
                    state.MoodEvents.Remove(first);
                    state.MoodEvents.Remove(second);
                    continue;
                }

                first.EffectId = second.EffectId = "VG_DivorceGrief";
                first.RelatedWorkerId = second.TargetId;
                second.RelatedWorkerId = first.TargetId;
            }
        }

        private void ApplyMoodEvents(SaveState state, IList<object> workers, int day)
        {
            for (int i = state.MoodEvents.Count - 1; i >= 0; i--)
            {
                MoodEvent moodEvent = state.MoodEvents[i];
                if (moodEvent.EndDay < day)
                {
                    state.MoodEvents.RemoveAt(i);
                    continue;
                }
                StartWorkerEffect(FindWorkerById(workers, moodEvent.TargetId), moodEvent.EffectId);
            }
        }

        private static void AddMoodEvent(SaveState state, string targetId, string effectId, int currentDay, int durationDays, string relatedWorkerId = null)
        {
            if (String.IsNullOrEmpty(targetId) || String.IsNullOrEmpty(effectId)) return;
            foreach (MoodEvent existing in state.MoodEvents)
            {
                if (existing.TargetId != targetId || existing.EffectId != effectId || existing.RelatedWorkerId != relatedWorkerId) continue;
                existing.EndDay = Math.Max(existing.EndDay, currentDay + durationDays - 1);
                return;
            }
            state.MoodEvents.Add(new MoodEvent { TargetId = targetId, EffectId = effectId, RelatedWorkerId = relatedWorkerId, EndDay = currentDay + durationDays - 1 });
        }

        private static float GetDistance(object first, object second)
        {
            MethodInfo getTransform = AccessTools.Method(first.GetType(), "GetTransform");
            MethodInfo getOtherTransform = AccessTools.Method(second.GetType(), "GetTransform");
            object firstTransform = getTransform == null ? null : getTransform.Invoke(first, null);
            object secondTransform = getOtherTransform == null ? null : getOtherTransform.Invoke(second, null);
            Transform a = firstTransform as Transform;
            Transform b = secondTransform as Transform;
            return a == null || b == null ? Single.MaxValue : Vector3.Distance(a.position, b.position);
        }

        private void StartWorkerEffect(object worker, string effectId)
        {
            if (!RuntimeEffectRegistry.EnsureRegistered()) return;
            object stats = GetWorkerStats(worker);
            if (stats == null) return;
            MethodInfo isActive = AccessTools.Method(stats.GetType(), "IsEffectorActive", new[] { typeof(string) });
            if (isActive != null && (bool)isActive.Invoke(stats, new object[] { effectId })) return;
            MethodInfo start = AccessTools.Method(stats.GetType(), "StartEffector", new[] { typeof(string), typeof(float), typeof(bool), typeof(int), typeof(string) });
            if (start == null) return;
            try { start.Invoke(stats, new object[] { effectId, 1f, false, 0, String.Empty }); }
            catch (Exception exception) { Logger.LogWarning("Could not start " + effectId + ": " + exception.Message); }
        }

        private void EndWorkerEffect(object worker, string effectId)
        {
            object stats = GetWorkerStats(worker);
            MethodInfo end = stats == null ? null : AccessTools.Method(stats.GetType(), "EndEffector", new[] { typeof(string) });
            if (end != null)
            {
                try
                {
                    // The native API refuses to end a timed effect early. Expire this one
                    // instance first, then let the game reverse modifiers and raise its event.
                    if (effectId.StartsWith("VG_", StringComparison.Ordinal))
                    {
                        var active = AccessTools.Method(stats.GetType(), "GetActiveEffectors")?.Invoke(stats, null) as IList;
                        object date = AccessTools.Field(stats.GetType(), "dateCache")?.GetValue(stats);
                        object minutes = date == null ? null : AccessTools.Property(date.GetType(), "MinutesTotal")?.GetValue(date);
                        if (active != null && minutes != null)
                        {
                            for (int i = 0; i < active.Count; i++)
                            {
                                object entry = active[i];
                                if (!String.Equals(Convert.ToString(AccessTools.Property(entry.GetType(), "Name")?.GetValue(entry)), effectId, StringComparison.Ordinal)) continue;
                                object blueprint = AccessTools.Property(entry.GetType(), "Blueprint")?.GetValue(entry);
                                object duration = blueprint == null ? null : AccessTools.Property(blueprint.GetType(), "Duration")?.GetValue(blueprint);
                                FieldInfo startTime = AccessTools.Field(entry.GetType(), "startTime");
                                if (duration != null && startTime != null)
                                {
                                    startTime.SetValue(entry, Convert.ToInt64(minutes) - (long)Math.Ceiling(Convert.ToDouble(duration)) - 1L);
                                    active[i] = entry;
                                }
                                break;
                            }
                        }
                    }
                    end.Invoke(stats, new object[] { effectId });
                }
                catch (Exception exception) { Logger.LogWarning("Could not end " + effectId + ": " + exception.Message); }
            }
        }

        private static object GetWorkerStats(object worker)
        {
            PropertyInfo property = worker == null ? null : AccessTools.Property(worker.GetType(), "Stats");
            return property == null ? null : property.GetValue(worker, null);
        }

        private static bool AddFamilyLink(SaveState state, string motherId, string fatherId, string childId)
        {
            foreach (FamilyLink existing in state.FamilyLinks)
                if (String.Equals(existing.ChildId, childId, StringComparison.Ordinal)) return false;
            state.FamilyLinks.Add(new FamilyLink
            {
                ChildId = childId,
                MotherId = motherId,
                ParentIds = new List<string> { motherId, fatherId },
                BirthDay = NSMedieval.WorldDate.Current.DaysTotal,
                InfantCareUntilDay = NSMedieval.WorldDate.Current.DaysTotal + 2L * NSMedieval.WorldDate.Current.DaysInSeason
            });
            return true;
        }

        private static string GetActiveSpouseId(SaveState state, string personId)
        {
            foreach (Relationship relationship in state.Relationships)
            {
                if (relationship.Ended) continue;
                if (String.Equals(relationship.PersonA, personId, StringComparison.Ordinal)) return relationship.PersonB;
                if (String.Equals(relationship.PersonB, personId, StringComparison.Ordinal)) return relationship.PersonA;
            }
            return String.Empty;
        }

        internal bool IsActiveSpouse(object worker, object other)
        {
            if (!GameplayEnabled || runtimeState == null || worker == null || other == null) return false;
            string workerId = GetStableWorkerId(worker);
            string otherId = GetStableWorkerId(other);
            return !String.IsNullOrEmpty(workerId) && !String.IsNullOrEmpty(otherId) &&
                String.Equals(GetActiveSpouseId(runtimeState, workerId), otherId, StringComparison.Ordinal);
        }

        private bool HasRequiredMutualAffection(object first, object second)
        {
            float required = MinimumConceptionAffection == null ? 80f : MinimumConceptionAffection.Value;
            float firstToSecond = GetAffectionTowards(first, second);
            float secondToFirst = GetAffectionTowards(second, first);
            return firstToSecond >= required && secondToFirst >= required;
        }

        private float GetAffectionTowards(object fromWorker, object targetWorker)
        {
            if (fromWorker == null || targetWorker == null) return Single.MinValue;
            MethodInfo getAffection = AccessTools.Method(fromWorker.GetType(), "GetAffectionTowards",
                new[] { AccessTools.TypeByName("NSMedieval.State.CreatureBase") });
            if (getAffection != null)
            {
                try { return Convert.ToSingle(getAffection.Invoke(fromWorker, new[] { targetWorker })); }
                catch (Exception exception)
                {
                    if (!affectionApiWarningLogged)
                    {
                        affectionApiWarningLogged = true;
                        Logger.LogWarning("Could not read the game's mutual affection value: " + exception.Message);
                    }
                }
            }
            else if (!affectionApiWarningLogged)
            {
                affectionApiWarningLogged = true;
                Logger.LogWarning("The game's social affection API was not found; conception requires that API and will remain disabled until available.");
            }
            return Single.MinValue;
        }

        internal void NotifyDeparture(object worker, string reason)
        {
            if (!GameplayEnabled) return;
            RuntimeEffectRegistry.EnsureRegistered();
            string id = GetStableWorkerId(worker);
            if (String.IsNullOrEmpty(id)) return;
            SaveState state;
            string path;
            string save;
            if (!TryLoadState(out state, out path, out save)) return;
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            IList<object> workers = manager == null ? new List<object>() : GetWorkers(manager);
            InterruptPregnancyForMother(state, path, workers, id);
            if (state.HandledLosses.Contains(id)) return;

            foreach (Relationship relationship in state.Relationships)
            {
                if (relationship.Ended || (relationship.PersonA != id && relationship.PersonB != id)) continue;
                relationship.Ended = true;
                relationship.EndReason = reason;
                string survivorId = relationship.PersonA == id ? relationship.PersonB : relationship.PersonA;
                StartWorkerEffect(FindWorkerById(workers, survivorId), "VG_FamilyGrief");
                AddMoodEvent(state, survivorId, "VG_FamilyGrief", state.LastProcessedDay, 5);
            }
            foreach (FamilyLink link in state.FamilyLinks)
            {
                if (link.ChildId == id)
                {
                    foreach (string parentId in link.ParentIds)
                        if (parentId != id)
                        {
                            StartWorkerEffect(FindWorkerById(workers, parentId), "VG_FamilyGrief");
                            AddMoodEvent(state, parentId, "VG_FamilyGrief", state.LastProcessedDay, 5);
                        }
                }
                else if (link.ParentIds.Contains(id))
                {
                    if (link.ChildId != id)
                    {
                        StartWorkerEffect(FindWorkerById(workers, link.ChildId), "VG_FamilyGrief");
                        AddMoodEvent(state, link.ChildId, "VG_FamilyGrief", state.LastProcessedDay, 5);
                    }
                    foreach (string otherParentId in link.ParentIds)
                        if (otherParentId != id)
                        {
                            StartWorkerEffect(FindWorkerById(workers, otherParentId), "VG_FamilyGrief");
                            AddMoodEvent(state, otherParentId, "VG_FamilyGrief", state.LastProcessedDay, 5);
                        }
                }
            }
            state.HandledLosses.Add(id);
            SaveStateFile(path, state);
        }

        private void InterruptPregnancyForMother(SaveState state, string path, IList<object> workers, string motherId)
        {
            bool changed = false;
            for (int i = state.Pregnancies.Count - 1; i >= 0; i--)
            {
                Pregnancy pregnancy = state.Pregnancies[i];
                if (!String.Equals(pregnancy.MotherId, motherId, StringComparison.Ordinal)) continue;
                RestoreMotherWeight(pregnancy, workers);
                EndWorkerEffect(FindWorkerById(workers, motherId), "VG_PregnancyCombat");
                pregnantIds.Remove(motherId);
                state.Pregnancies.RemoveAt(i);
                changed = true;
            }
            if (changed) SaveStateFile(path, state);
        }

        private static object GetCharacterInfo(object worker)
        {
            MethodInfo getCharacterInfo = worker == null ? null : AccessTools.Method(worker.GetType(), "GetCharacterInfo");
            return getCharacterInfo == null ? null : getCharacterInfo.Invoke(worker, null);
        }

        private ParentCandidate MakeCandidate(object worker)
        {
            if (worker == null) return null;
            MethodInfo isWorker = AccessTools.Method(worker.GetType(), "IsWorker");
            if (isWorker == null || !(bool)isWorker.Invoke(worker, null)) return null;

            MethodInfo getInfo = AccessTools.Method(worker.GetType(), "GetInfo");
            object info = getInfo == null ? null : getInfo.Invoke(worker, null);
            if (info == null) return null;

            PropertyInfo age = AccessTools.Property(info.GetType(), "Age");
            PropertyInfo bodyTypeProperty = AccessTools.Property(info.GetType(), "BodyType");
            MethodInfo getCharacterInfo = AccessTools.Method(worker.GetType(), "GetCharacterInfo");
            if (age == null || bodyTypeProperty == null) return null;

            object bodyType = bodyTypeProperty.GetValue(info);
            string id = GetStableWorkerId(worker);
            if (String.IsNullOrEmpty(id)) return null;
            string lastName = String.Empty;
            float weightCoefficient = 0f;
            bool hasWeightCoefficient = false;
            if (getCharacterInfo != null)
            {
                object character = getCharacterInfo.Invoke(worker, null);
                PropertyInfo lastNameProperty = character == null ? null : character.GetType().GetProperty("LastName");
                if (lastNameProperty != null) lastName = Convert.ToString(lastNameProperty.GetValue(character, null));
                PropertyInfo getWeight = character == null ? null : AccessTools.Property(character.GetType(), "WeightCoefficient");
                if (getWeight != null)
                {
                    weightCoefficient = Convert.ToSingle(getWeight.GetValue(character));
                    hasWeightCoefficient = true;
                }
            }

            return new ParentCandidate { Id = id, Age = Convert.ToInt32(age.GetValue(info)), BodyType = Convert.ToString(bodyType), LastName = lastName, WeightCoefficient = weightCoefficient, HasWeightCoefficient = hasWeightCoefficient };
        }

        private IList<object> GetFamilyWorkers(object workerManager)
        {
            IList<object> workers = GetWorkers(workerManager);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object worker in workers) ids.Add(GetStableWorkerId(worker));
            var everywhere = NSMedieval.Manager.WorkerManager.WorkersEverywhere;
            if (everywhere != null)
                foreach (var worker in everywhere)
                    if (worker != null && ids.Add(GetStableWorkerId(worker))) workers.Add(worker);
            return workers;
        }

        private IList<object> GetWorkers(object workerManager)
        {
            List<object> result = new List<object>();
            PropertyInfo property = workerManager.GetType().GetProperty("AllWorkers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            object dictionary = property == null ? null : property.GetValue(workerManager, null);
            IEnumerable enumerable = dictionary as IEnumerable;
            if (enumerable == null) return result;
            foreach (object entry in enumerable)
            {
                PropertyInfo key = entry.GetType().GetProperty("Key");
                if (key != null)
                {
                    object worker = key.GetValue(entry, null);
                    if (worker != null) result.Add(worker);
                }
            }
            return result;
        }

        private object FindSingletonOrSceneObject(string typeName)
        {
            Type type = AccessTools.TypeByName(typeName);
            return type == null ? null : FindSingletonOrSceneObject(type);
        }

        private object FindSingletonOrSceneObject(Type type)
        {
            PropertyInfo instanceProperty = AccessTools.Property(type, "Instance");
            MethodInfo instanceGetter = instanceProperty == null ? null : instanceProperty.GetGetMethod(true);
            if (instanceProperty != null && instanceGetter != null && instanceGetter.IsStatic && instanceProperty.GetIndexParameters().Length == 0)
            {
                object instance = instanceProperty.GetValue(null, null);
                if (instance != null) return instance;
            }
            FieldInfo instanceField = AccessTools.Field(type, "Instance");
            if (instanceField != null && instanceField.IsStatic)
            {
                object instance = instanceField.GetValue(null);
                if (instance != null) return instance;
            }
            return UnityEngine.Object.FindObjectOfType(type);
        }

        private bool TryLoadState(out SaveState state, out string statePath, out string savePath)
        {
            state = null;
            statePath = null;
            savePath = null;
            Type controllerType = AccessTools.TypeByName("NSMedieval.GlobalSaveController");
            MethodInfo getPath = controllerType == null ? null : AccessTools.Method(controllerType, "GetCurrentSaveFilePath");
            object village = controllerType == null ? null : AccessTools.Property(controllerType, "CurrentVillageData")?.GetValue(null);
            if (getPath == null || village == null)
                return false;
            savePath = Convert.ToString(getPath.Invoke(null, null));
            if (String.IsNullOrEmpty(savePath)) return false;
#if REPRODUCTION_TEST
            if (!IsReproductionTestSave(savePath)) return false;
#endif

            if (ReferenceEquals(failedStateVillage, village)) return false;
            statePath = GetStatePath(savePath);
            if (ReferenceEquals(runtimeVillage, village) && runtimeState != null)
            {
                state = runtimeState;
                return true;
            }
            try
            {
                if (!File.Exists(statePath)) RestoreFamily(savePath, statePath);
                if (File.Exists(statePath))
                {
                    string json = File.ReadAllText(statePath);
                    state = ParseFamily(json);
                    ArchiveFamily(savePath, statePath, json);
                }
            }
            catch (Exception exception)
            {
                failedStateVillage = village;
                Logger.LogError("Family state unavailable. Family writes suspended for this settlement: " + exception.Message);
                return false;
            }
            if (state == null) state = new SaveState();
            if (state.Pregnancies == null) state.Pregnancies = new List<Pregnancy>();
            if (state.Relationships == null) state.Relationships = new List<Relationship>();
            if (state.FamilyLinks == null) state.FamilyLinks = new List<FamilyLink>();
            if (state.HandledLosses == null) state.HandledLosses = new List<string>();
            if (state.MoodEvents == null) state.MoodEvents = new List<MoodEvent>();
            if (state.SleepOverlaps == null) state.SleepOverlaps = new List<SleepOverlap>();
            if (state.Aging == null) state.Aging = new Dictionary<string, AgingRecord>();
            runtimeVillage = village;
            runtimeState = state;
            return true;
        }

        internal void ResetRuntimeState()
        {
            familyTreePerson = null;
            familyTreeRows.Clear();
            RunFeature("Clear visuals", ClearFamilyVisuals);
#if REPRODUCTION_TEST
            originalTestScales.Clear();
            testBellyObjects.Clear();
            testSceneReady = false;
#endif
            failedStateVillage = null;
            runtimeState = null;
            infantsInCare.Clear();
            childApprentices.Clear();
            nursingMotherIds.Clear();
            runtimeVillage = null;
            activeSavePath = String.Empty;
            pregnantIds.Clear();
            selectedPartnerA = String.Empty;
            selectedPartnerB = String.Empty;
        }

        internal void SnapshotSavedVillage(object village, string savePath)
        {
            if (!GameplayEnabled || runtimeState == null || !ReferenceEquals(village, runtimeVillage) || String.IsNullOrEmpty(savePath)) return;
#if REPRODUCTION_TEST
            if (!IsReproductionTestSave(savePath)) return;
#endif
            if (ReferenceEquals(failedStateVillage, village)) return;
            WriteStateSnapshot(savePath, runtimeState);
        }

        internal void SnapshotManualSave(string path)
        {
            if (!GameplayEnabled || runtimeState == null || String.IsNullOrEmpty(path) || !File.Exists(path)) return;
            SnapshotSavedVillage(runtimeVillage, path);
        }

        private static string GetStatePath(string savePath)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(savePath).ToLowerInvariant()));
                string fingerprint = BitConverter.ToString(hash).Replace("-", String.Empty);
                return Path.Combine(Paths.ConfigPath, "VillageGenerations", fingerprint + ".json");
            }
        }

        private void SaveStateFile(string path, SaveState state)
        {
            // Changes belong to the running settlement until the game successfully saves it.
            runtimeState = state;
        }

        private void WriteStateSnapshot(string savePath, SaveState state)
        {
            try
            {
                string path = GetStatePath(savePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporaryPath = path + ".tmp";
                string json = JsonConvert.SerializeObject(state, Formatting.Indented);
                File.WriteAllText(temporaryPath, json);
                if (File.Exists(path))
                {
                    try { File.Replace(temporaryPath, path, null); }
                    catch { File.Copy(temporaryPath, path, true); File.Delete(temporaryPath); }
                }
                else File.Move(temporaryPath, path);
                Logger.LogInfo("Reproduction snapshot saved for " + Path.GetFileName(savePath));
                ArchiveFamily(savePath, path, json);
            }
            catch (Exception exception)
            {
                Logger.LogError("Could not persist reproduction state: " + exception.Message);
            }
        }

        private static int CountPendingPregnancies(SaveState state)
        {
            return state.Pregnancies.Count;
        }

        private static float ClampChance(float chance)
        {
            return Math.Max(0f, Math.Min(1f, chance));
        }

        private sealed class ParentCandidate
        {
            public string Id;
            public string BodyType;
            public string LastName;
            public int Age;
            public float WeightCoefficient;
            public bool HasWeightCoefficient;
        }

        private sealed class ParentPair
        {
            public ParentCandidate Mother;
            public ParentCandidate Father;
        }

        [Serializable]
        private sealed class SaveState
        {
            public int SchemaVersion = 2;
            public int LastProcessedDay = -1;
            public List<Pregnancy> Pregnancies = new List<Pregnancy>();
            public List<Relationship> Relationships = new List<Relationship>();
            public List<FamilyLink> FamilyLinks = new List<FamilyLink>();
            public List<string> HandledLosses = new List<string>();
            public List<MoodEvent> MoodEvents = new List<MoodEvent>();
            public List<SleepOverlap> SleepOverlaps = new List<SleepOverlap>();
            public Dictionary<string, AgingRecord> Aging = new Dictionary<string, AgingRecord>();
        }

        [Serializable]
        private sealed class SleepOverlap
        {
            public string WorkerId;
            public string SpouseId;
            public string RoomCenter;
            public long TimeMinutes;
        }

        [Serializable]
        private sealed class Pregnancy
        {
            public string MotherId;
            public string FatherId;
            public string MotherName;
            public string FatherName;
            public string InheritedSkinColor;
            public string InheritedHairColor;
            public string ChildId;
            public string FamilyName;
            public int DueDay;
            public long? BeganDay;
            public int? LatePregnancyDay;
            public string Status;
            public float OriginalMotherWeightCoefficient;
            public bool HasOriginalMotherWeightCoefficient;
        }

        [Serializable]
        private sealed class Relationship
        {
            public string PersonA;
            public string PersonB;
            public bool Ended;
            public string EndReason;
        }

        [Serializable]
        private sealed class FamilyLink
        {
            public string ChildId;
            public string MotherId;
            public List<string> ParentIds = new List<string>();
            public long? BirthDay;
            public long InfantCareUntilDay;
            public bool AwaitingParentsMarriage;
            public Dictionary<NSMedieval.StatsSystem.SkillType, float> SkillPractice;
        }

        [Serializable]
        private sealed class MoodEvent
        {
            public string TargetId;
            public string EffectId;
            public string RelatedWorkerId;
            public int EndDay;
        }
    }

#if !REPRODUCTION_TEST
    internal sealed class VillageGenerationsMenu : MonoBehaviour
    {
        internal Plugin Owner;
        private void Update()
        {
            if (Owner == null) return;
            Owner.UpdateMenuState();
        }
        private void OnGUI() { if (Owner != null) Owner.RenderControls(); }
    }
#endif

    [HarmonyPatch]
    internal static class WorkerSocialSpousePatch
    {
        private static MethodInfo getHumanoid;

        private static MethodBase TargetMethod()
        {
            Type panel = AccessTools.TypeByName("NSMedieval.UI.WorkerSocialExtraPanel");
            if (panel == null) return null;
            getHumanoid = AccessTools.PropertyGetter(panel, "Humanoid");
            return getHumanoid == null ? null : AccessTools.Method(panel, "GetAffectionEntryText",
                new[] { typeof(NSMedieval.State.HumanoidInstance) });
        }

        private static void Postfix(object __instance, object __0, ref string __result)
        {
            Plugin plugin = Plugin.Instance;
            if (plugin != null && plugin.GameplayEnabled && !String.IsNullOrEmpty(__result) &&
                plugin.IsActiveSpouse(getHumanoid.Invoke(__instance, null), __0))
                __result += "  ♥ 配偶";
        }
    }

    [HarmonyPatch(typeof(NSMedieval.State.HumanoidInstance), "OnChangeDate")]
    internal static class ChildBirthdayPatch
    {
        private static void Postfix(NSMedieval.State.HumanoidInstance __instance) =>
            Plugin.Instance?.RestoreAgeAfterDateChange(__instance);
    }

    [HarmonyPatch(typeof(NSMedieval.Goap.GoalScheduler), "GatherStartableGoals")]
    internal static class InfantJobSchedulerPatch
    {
        internal static bool IsJob(NSMedieval.Goap.Goal goal) =>
            goal != null && NSMedieval.Repository.JobRepository.Instance.IsJobGoal(goal.Id);

        private static void Postfix(NSMedieval.Goap.GoalScheduler __instance)
        {
            if (Plugin.Instance?.IsInfantInCare(__instance.Agent) == true)
                __instance.StartableGoals.RemoveAll(candidate => IsJob(candidate.Goal));
        }
    }

    [HarmonyPatch(typeof(NSMedieval.Goap.Agent), "ForceNextGoal", new[] { typeof(NSMedieval.Goap.Goal) })]
    internal static class InfantJobStartPatch
    {
        private static bool Prefix(NSMedieval.Goap.Agent __instance, NSMedieval.Goap.Goal __0) =>
            Plugin.Instance?.IsInfantInCare(__instance.AgentOwner) != true || !InfantJobSchedulerPatch.IsJob(__0);
    }

    [HarmonyPatch]
    internal static class MainMenuInitializationPatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method("NSMedieval.UI.MainMenuView:Start", Type.EmptyTypes);
        }

        private static void Postfix(object __instance)
        {
#if !REPRODUCTION_TEST
            Plugin.Instance?.RegisterMainMenu(__instance);
#endif
        }
    }

    [HarmonyPatch]
    internal static class WorldTimeTickPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("NSMedieval.WorldTimeManager");
            return type == null ? null : AccessTools.Method(type, "OnTickTime", new[] { typeof(float) });
        }

        private static void Postfix()
        {
            try
            {
                Plugin plugin = Plugin.Instance;
                if (plugin == null || !plugin.GameplayEnabled) return;
#if !REPRODUCTION_TEST
                if (!plugin.PollCalendar()) return;
#endif
                plugin.OnGameDay(NSMedieval.WorldDate.Current.DaysTotal);
            }
            catch (Exception exception)
            {
                if (Plugin.Instance != null) Plugin.Instance.LogPatchError("Daily reproduction update failed: " + exception);
            }
        }
    }

    [HarmonyPatch]
    internal static class WorkerManagerLoadPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("NSMedieval.Manager.WorkerManager");
            return type == null ? null : AccessTools.Method(type, "OnLoadingComplete");
        }

        private static void Postfix()
        {
            try
            {
                Plugin plugin = Plugin.Instance;
                if (plugin != null)
                {
                    plugin.ResetRuntimeState();
#if !REPRODUCTION_TEST
                    plugin.CaptureSettlementChoice();
#endif
                    plugin.OnGameLoaded();
#if REPRODUCTION_TEST
                    plugin.MarkTestSceneReady();
#endif
                }
            }
            catch (Exception exception)
            {
                if (Plugin.Instance != null) Plugin.Instance.LogPatchError("Pregnancy/family state recovery after load failed: " + exception);
            }
        }
    }

    [HarmonyPatch]
    internal static class SaveSnapshotPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("NSMedieval.State.ZipSaveData");
            return type == null ? null : AccessTools.Method(type, "ZipSave", Type.EmptyTypes);
        }

        private static void Postfix(object __instance, bool __result)
        {
            if (!__result || __instance == null) return;
            try
            {
                string path = Convert.ToString(AccessTools.Field(__instance.GetType(), "ZipFileName")?.GetValue(__instance));
                Plugin.Instance?.SnapshotSavedVillage(__instance, path);
            }
            catch (Exception exception) { Plugin.Instance?.LogPatchError("Reproduction snapshot failed: " + exception); }
        }
    }

    [HarmonyPatch]
    internal static class ManualSaveSnapshotPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Method("NSMedieval.GlobalSaveController:SaveCurrentVillage", new[] { typeof(string) });

        private static void Postfix(object __result)
        {
            if (__result == null) return;
            try
            {
                string path = Convert.ToString(AccessTools.Property(__result.GetType(), "FilePath")?.GetValue(__result));
                Plugin.Instance?.SnapshotManualSave(path);
            }
            catch (Exception exception) { Plugin.Instance?.LogPatchError("Manual save snapshot failed: " + exception); }
        }
    }

    [HarmonyPatch]
    internal static class PregnancyCombatPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("NSMedieval.State.HumanoidInstance");
            return type == null ? null : AccessTools.Method(type, "GetAttackDamageModifier");
        }

        private static void Postfix(object __instance, ref float __result)
        {
            Plugin plugin = Plugin.Instance;
            if (plugin == null || !plugin.HasActivePregnancies) return;
            string id = Plugin.GetStableWorkerId(__instance);
            __result *= plugin.GetPregnancyDamageMultiplier(id);
        }
    }

    [HarmonyPatch]
    internal static class HumanoidDeathPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("NSMedieval.State.HumanoidInstance");
            return type == null ? null : AccessTools.Method(type, "OnHealthDepleted", new[] { typeof(bool) });
        }

        private static void Postfix(object __instance)
        {
            try
            {
                MethodInfo isWorker = __instance == null ? null : AccessTools.Method(__instance.GetType(), "IsWorker");
                if (isWorker != null && (bool)isWorker.Invoke(__instance, null) && Plugin.Instance != null)
                    Plugin.Instance.NotifyDeparture(__instance, "death");
            }
            catch (Exception exception)
            {
                if (Plugin.Instance != null) Plugin.Instance.LogPatchError("Death relation update failed: " + exception.Message);
            }
        }
    }

    [HarmonyPatch]
    internal static class WorkerBanishPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("NSMedieval.WorkerController");
            return type == null ? null : AccessTools.Method(type, "BanishWorker");
        }

        private static void Prefix(object __0)
        {
            try
            {
                MethodInfo isWorker = __0 == null ? null : AccessTools.Method(__0.GetType(), "IsWorker");
                if (isWorker != null && (bool)isWorker.Invoke(__0, null) && Plugin.Instance != null)
                    Plugin.Instance.NotifyDeparture(__0, "banished");
            }
            catch (Exception exception)
            {
                if (Plugin.Instance != null) Plugin.Instance.LogPatchError("Banishment relation update failed: " + exception.Message);
            }
        }
    }
}
