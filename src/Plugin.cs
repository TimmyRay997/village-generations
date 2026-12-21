using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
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
#if VG_WARDROBE
        public const string PluginVersion = "0.5.3";
#elif VG_NEXT
        public const string PluginVersion = "0.5.1";
#elif TREE_PREVIEW
        // BepInEx 5 parses System.Version. Keep the pre-release suffix on the package only.
        public const string PluginVersion = "0.5.0";
#else
        public const string PluginVersion = "0.4.2";
#endif
        private string previousGameDirectory;
        private object failedStateVillage;
        // Roughly 80% cumulative chance over 24 eligible daily rolls.
        private const float DefaultConceptionChance = 0.065f;
        // Elapsed game days. The birth day is day zero, independent of aging mode.
        private const int InfantCareDays = 12;

        internal static Plugin Instance;
        internal ConfigEntry<bool> EnabledSetting;
        internal ConfigEntry<float> DailyConceptionChance;
        internal ConfigEntry<int> GestationDays;
        internal ConfigEntry<bool> PreventConceptionWhileNursing;
        private ConfigEntry<bool> filterCloseKin;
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
        private string cachedSavePath, cachedStatePath;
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
            // Keep shared family snapshots beside the game’s actual save directory, including isolated test profiles.
            archiveRoot = Path.Combine(Path.GetDirectoryName(NSMedieval.GlobalSaveController.GetDefaultSaveFolder()), "VillageGenerations", "Backups");
            previousGameDirectory = Config.Bind("Migration", "PreviousGameDirectory", "",
                "Optional old installation containing BepInEx. Only for importing pre-0.4.1 saves. Clear after migration.").Value;
            EnabledSetting = Config.Bind("General", "Enabled", true, "Enable natural settler reproduction.");
            DailyConceptionChance = Config.Bind("Reproduction", "DailyConceptionChance", DefaultConceptionChance,
                "Daily conception chance for a designated eligible spouse pair.");
            filterCloseKin = Config.Bind("Family", "FilterCloseKin", false,
                "Exclude close blood relatives from new marriages and conception rolls. Existing marriages and pregnancies are preserved.");
            filterCloseKin.SettingChanged += (sender, args) => RefreshMarriageBlock();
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

#if VG_NEXT
            inheritReligion = Config.Bind("Family", "InheritReligion", true, "Choose one known parent's religious alignment for a newborn.");
#if VG_WARDROBE
            childOutfits = Config.Bind("Appearance", "ChildOutfits", false, "Experimental children's proportions and clothes. Original armour and equipment take priority.");
            maternityOutfits = Config.Bind("Appearance", "MaternityOutfits", false, "Fitted maternity clothes. Normally visible from the middle third in supported civilian outfits.");
            maternityOverArmor = Config.Bind("Appearance", "MaternityOverArmor", false,
                "With MaternityOutfits enabled, show the dress from early pregnancy even over body armour. Visual only. Headgear, weapons and armour stats are retained.");
            maternityPose = Config.Bind("Appearance", "MaternityPose", false,
                "Optional relaxed hand pose on the maternity dress when idle or walking with free hands. Uses cosmetic joints only.");
#else
            summerBump = Config.Bind("Pregnancy", "SummerClothesPreview", false, "Experimental visual for unarmoured summer clothing during mid and late pregnancy.");
#endif
#endif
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
                typeof(MainMenuInitializationPatch), typeof(MenuShortcutPatch), typeof(SettlementReloadPatch), typeof(WorldTimeTickPatch), typeof(PregnancyCombatPatch),
                typeof(HumanoidDeathPatch), typeof(WorkerBanishPatch),
                typeof(InfantJobSchedulerPatch), typeof(InfantJobStartPatch), typeof(ChildWorkExperiencePatch), typeof(ChildBirthdayPatch),
                typeof(CoupleBedroomEffectPatch), typeof(CoupleRoleBedroomPatch), typeof(MissingMoodEffectNamePatch), typeof(MissingMoodTooltipPatch),
#if VG_NEXT
                typeof(ChangingClothesPatch),
#endif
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
            Type menuType = typeof(NSMedieval.UI.MainMenuView);
            if (menuType == null || UnityEngine.Object.FindObjectOfType(menuType) == null) return;
            InitializeMenu("rendered MainMenuView");
        }

        private void Update()
        {
#if REPRODUCTION_TEST
            PollTestCommand();
            PollTestChildAppearance();
            bool controlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (controlHeld && Input.GetKeyDown(KeyCode.F7)) ToggleFamilyUi();
            if (controlHeld && Input.GetKeyDown(KeyCode.F8)) ToggleSettingsUi();
#endif

        }

#if !REPRODUCTION_TEST
        private bool compactSettingsOpen;
        private bool compactFamilyOpen;
        private bool enableNextSettlement => menuChoice ?? autoEnable;
        private bool settlementEnabled;
        internal bool ReloadingSettlement;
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
        private bool familyRosterReadOnly;

        private sealed class FamilyMenuRow
        {
            public string Id;
            public string Label;
#if VG_NEXT
            public GUIContent Display;
#endif
#if TREE_PREVIEW
            public bool TreeOnly;
#endif
        }

        internal bool PollCalendar()
        {
            if (!GameplayEnabled || Time.unscaledTime < nextDayCheck) return false;
            nextDayCheck = Time.unscaledTime + 0.5f;
            return true;
        }

        internal void CaptureSettlementChoice()
        {
            ReloadingSettlement=false;
            if (!settlementLoaded) settlementEnabled = enableNextSettlement;
            settlementLoaded = true;
            settlementStatus = (settlementEnabled ? "开启" : "关闭") + (menuChoice.HasValue ? "（菜单）" : "（配置）");
            ReportStartup();
            compactSettingsOpen = false;
            compactFamilyOpen = false;
            familyMenuRows.Clear();
#if VG_NEXT
            ResetRosterDisplay();
#endif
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
                homeViewType = homeViewType ?? typeof(NSMedieval.UI.MainMenuView);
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
            if(!unavailableFeatures.Contains("Menu input"))
                try { UpdateInputBounds(); }
                catch(Exception e) { unavailableFeatures.Add("Menu input"); Logger.LogWarning("Menu input unavailable: "+e); }
            if (ReloadingSettlement) return;
#if TREE_PREVIEW
            if (treeDirty && settlementLoaded && settlementEnabled && compactSettingsOpen && compactFamilyOpen)
            {
                treeDirty = false;
                refreshFamilyRows = true;
                if (familyTreePerson != null) RunFeature("Refresh family tree", () =>
                {
                    RefreshFamilyTree(familyTreePerson);
                    centerTree = false;
                });
            }
#endif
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

        internal bool CanUseShortcut(KeyCode key) =>
            !hideControls && controlsHost!=null && !ReloadingSettlement &&
            !unavailableFeatures.Contains("Menu drawing") && Screen.width>=600 && Screen.height>=400 &&
            (!settlementLoaded || settlementEnabled) &&
            (key==KeyCode.F8 || (settlementLoaded && key==KeyCode.F7));

        internal void DrawMainControls()
        {
            if (ReloadingSettlement || Screen.width < 600 || Screen.height < 400) return;
            bool onHome = !settlementLoaded;
            if (!onHome && !settlementEnabled) return;
            // The old Unity canvas is not used by the compact menu. Handle shortcuts
            // on its live IMGUI host and leave bare F7/F8 available to the game.
            var input=Event.current;
            if(input.type==EventType.KeyDown && input.control && CanUseShortcut(input.keyCode))
            {
                bool family=input.keyCode==KeyCode.F7;
                compactSettingsOpen=!compactSettingsOpen || compactFamilyOpen!=family;
                compactFamilyOpen=compactSettingsOpen && family;
                familyTreePerson=null;
                refreshFamilyRows=compactFamilyOpen;
                compactSettingsScroll=Vector2.zero;
#if VG_NEXT
                rosterScroll=Vector2.zero;
#endif
                input.Use();
            }
            GUI.depth = -1000;
            if (GUI.Button(new Rect(20, 72, 185, 42), "Village Generations"))
            {
                compactSettingsOpen = !compactSettingsOpen;
#if VG_NEXT
                if(compactSettingsOpen && compactFamilyOpen) refreshFamilyRows=true;
#endif
            }
            if (mainMenuWasVisible && !reportedHomeButtonDraw && Event.current.type == EventType.Repaint)
            {
                reportedHomeButtonDraw = true;
                menuStatus = "主菜单按钮已执行绘制";
                ReportStartup();
                Logger.LogInfo("Main-menu button reached its first repaint. Screen=" +
                    Screen.width + "x" + Screen.height + ".");
            }
            if (!compactSettingsOpen) return;
#if TREE_PREVIEW
            if (!onHome && compactFamilyOpen && familyTreePerson != null)
            {
                DrawPedigreeWindow();
                return;
            }
#if VG_NEXT
            if (!onHome && compactFamilyOpen && failedStateVillage==null)
            {
                DrawFamilyRoster();
                return;
            }
#endif
#endif
            Rect controlsRect=new Rect(20, 120, 470, Math.Min(Screen.height - 140, 650));
#if TREE_PREVIEW
            PanelFill(controlsRect,TreeInk);
#endif
            GUILayout.BeginArea(controlsRect, GUI.skin.box);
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
            if (onHome)
            {
                bool filter = GUILayout.Toggle(filterCloseKin.Value, "近亲过滤（婚配与自然受孕）");
                if (filter != filterCloseKin.Value) SetConfigValue(filterCloseKin, filter);
            }
            if (!onHome && settlementEnabled)
            {
#if VG_NEXT
                if (familyReadNotice!=null) GUILayout.Label(familyReadNotice);
                if (failedStateVillage!=null)
                {
                    GUILayout.EndScrollView();
                    GUILayout.EndArea();
                    return;
                }
#endif
                if (GUILayout.Button(compactFamilyOpen ? "返回设置 · Back" : "婚配与家谱 · Family and marriage"))
                {
                    compactFamilyOpen = !compactFamilyOpen;
                    refreshFamilyRows = compactFamilyOpen;
#if VG_NEXT
                    rosterScroll=Vector2.zero;
                    compactSettingsScroll=Vector2.zero;
#endif
                }
                if (compactFamilyOpen)
                {
#if !VG_NEXT
                    DrawCompactFamily();
#endif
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
#if VG_NEXT
            DrawNextOptions();
#endif
            if (GUILayout.Button("Restore defaults")) RestoreDefaultSettings();
            GUILayout.Label("Changes are saved to the BepInEx config file.");
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }

        private void RefreshCompactFamily()
        {
            familyMenuRows.Clear();
            familyRosterReadOnly = OnExpeditionMap;
            if (!TryLoadState(out SaveState state, out _, out _)) return;
            object manager = NSMedieval.Manager.WorkerManager.Instance;
            if (manager == null) return;
            IList<object> workers = GetFamilyWorkers(manager);
            var localIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var present in GetWorkers(manager)) localIds.Add(GetStableWorkerId(present));
            foreach (object worker in workers)
            {
                ParentCandidate candidate = MakeCandidate(worker);
                if (candidate == null || state.HandledLosses.Contains(candidate.Id)) continue;
#if !TREE_PREVIEW
                if (candidate.Age < Math.Max(18, MinimumParentAge.Value)) continue;
#endif
                familyMenuRows.Add(new FamilyMenuRow
                {
#if TREE_PREVIEW
                    TreeOnly = familyRosterReadOnly || candidate.Age < Math.Max(18, MinimumParentAge.Value) || !localIds.Contains(candidate.Id),
#endif
                    Id = candidate.Id,
                    Label = FormatFamilyWorker(worker, candidate, state, workers) +
                        (localIds.Contains(candidate.Id) ? "" : " · 外出")
                });
            }
#if TREE_PREVIEW
            AppendHistoricalRows(state);
#endif
        }

#endif
        private string FormatFamilyWorker(object worker, ParentCandidate candidate, SaveState state, IList<object> workers)
        {
            string label = GetFamilyDisplayName(worker, candidate.Id) + " (" + candidate.Age + ")";
            string spouseId = state == null ? String.Empty : GetActiveSpouseId(state, candidate.Id);
            if (String.IsNullOrEmpty(spouseId)) return label;

            object spouse = FindWorkerById(workers, spouseId);
            string fallback = "#" + spouseId;
#if TREE_PREVIEW
            fallback = ProfileName(state, spouseId);
#endif
            return label + "  ·  配偶：" + GetFamilyDisplayName(spouse, fallback);
        }

        private static string GetFamilyDisplayName(object worker, string fallback)
        {
            if (worker == null) return fallback;
            MethodInfo getName = AccessTools.Method(worker.GetType(), "GetFullName");
            string name = Convert.ToString(getName?.Invoke(worker, null));
            return String.IsNullOrWhiteSpace(name) ? fallback : name;
        }

#if !REPRODUCTION_TEST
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
            GUILayout.Label(familyRosterReadOnly ? "远征中，家谱仅供查看。返回主聚落后可安排婚配。" :
                marriageBlock ?? ("A: " + selectedPartnerA + "    B: " + selectedPartnerB));
            foreach (FamilyMenuRow row in familyMenuRows)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(row.Label);
                if (!familyRosterReadOnly
#if TREE_PREVIEW
                    && !row.TreeOnly
#endif
                    )
                {
                    if (GUILayout.Button("A", GUILayout.Width(42))) SelectPartner(true, row.Id);
                    if (GUILayout.Button("B", GUILayout.Width(42))) SelectPartner(false, row.Id);
                }
                if (GUILayout.Button("家谱", GUILayout.Width(58))) RefreshFamilyTree(row.Id);
                GUILayout.EndHorizontal();
            }
            if (familyRosterReadOnly)
            {
                if (GUILayout.Button("刷新 · Refresh")) refreshFamilyRows = true;
                return;
            }
            GUILayout.BeginHorizontal();
            bool priorEnabled = GUI.enabled;
            GUI.enabled = priorEnabled && marriageBlock == null;
            if (GUILayout.Button("结婚 · Wedding")) { MarrySelectedWorkers(); refreshFamilyRows = true; }
            GUI.enabled = priorEnabled;
            if (GUILayout.Button("离婚 · Divorce A")) { DivorceSelectedWorker(); refreshFamilyRows = true; }
            if (GUILayout.Button("刷新 · Refresh")) refreshFamilyRows = true;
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
            object manager = NSMedieval.Manager.WorkerManager.Instance;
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
                CreateUiButton("A", row.transform, font, new Vector2(442f, 2f), new Vector2(48f, 34f), delegate { SelectPartner(true, workerId); RefreshFamilyUi(); });
                CreateUiButton("B", row.transform, font, new Vector2(496f, 2f), new Vector2(48f, 34f), delegate { SelectPartner(false, workerId); RefreshFamilyUi(); });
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
#if VG_NEXT
            if (!applyingDefaults && !Config.SaveOnConfigSet) Config.Save();
#else
            Config.Save();
#endif
        }

        private void RestoreDefaultSettings()
        {
#if VG_NEXT
            RestoreInOneWrite(ApplyDefaultValues);
            RefreshCurrentBodies();
        }

        private void ApplyDefaultValues()
        {
#endif
            SetConfigValue(DailyConceptionChance, DefaultConceptionChance);
            SetConfigValue(UnpairedDailyConceptionChance, DefaultConceptionChance);
            SetConfigValue(GestationDays, 30);
            SetConfigValue(PreventConceptionWhileNursing, true);
            SetConfigValue(filterCloseKin, false);
            SetConfigValue(MinimumParentAge, 16);
            SetConfigValue(MaximumFatherAge, 60);
            SetConfigValue(MinimumFemalePregnancyAge, 16);
            SetConfigValue(MaximumFemalePregnancyAge, 45);
            SetConfigValue(MinimumConceptionAffection, 80f);
            SetConfigValue(PopulationCap, 30);
            SetConfigValue(PregnancyWeightIncrease, 0.15f);
            SetConfigValue(agingMode,AgingMode.Normal);
#if VG_NEXT
            SetConfigValue(inheritReligion,true);
#if VG_WARDROBE
            SetConfigValue(childOutfits,false);
            SetConfigValue(maternityOutfits,false);
            SetConfigValue(maternityOverArmor,false);
            SetConfigValue(maternityPose,false);
#else
            SetConfigValue(summerBump,false);
#endif
#endif
        }

        private string GetWorkerDisplayNameById(string id)
        {
            object manager = NSMedieval.Manager.WorkerManager.Instance;
            if (manager == null || String.IsNullOrEmpty(id)) return "(none)";
            object worker = FindWorkerById(GetWorkers(manager), id);
            if (worker == null) return "(not in this settlement)";
            MethodInfo getName = AccessTools.Method(worker.GetType(), "GetFullName");
            return getName == null ? id : Convert.ToString(getName.Invoke(worker, null));
        }

        private void MarrySelectedWorkers()
        {
            if (!GameplayEnabled || OnExpeditionMap) return;
            RuntimeEffectRegistry.EnsureRegistered();
            if (String.IsNullOrEmpty(selectedPartnerA) || String.IsNullOrEmpty(selectedPartnerB) || selectedPartnerA == selectedPartnerB) return;
            SaveState state;
            string path;
            string save;
            if (!TryLoadState(out state, out path, out save)) return;
            marriageBlock = new Pedigree(state, filterCloseKin.Value).Block(selectedPartnerA, selectedPartnerB);
            if (state.HandledLosses.Contains(selectedPartnerA) || state.HandledLosses.Contains(selectedPartnerB))
                marriageBlock = "已离开聚落的村民不能婚配";
            if (marriageBlock != null) return;
            if (!String.IsNullOrEmpty(GetActiveSpouseId(state, selectedPartnerA)) || !String.IsNullOrEmpty(GetActiveSpouseId(state, selectedPartnerB))) return;
            object manager = NSMedieval.Manager.WorkerManager.Instance;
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
            if (!GameplayEnabled || OnExpeditionMap) return;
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
            object manager = NSMedieval.Manager.WorkerManager.Instance;
            IList<object> workers = manager == null ? new List<object>() : GetWorkers(manager);
            int day = GetCurrentGameDay(state.LastProcessedDay);
            ClearPartnerEffects(state, FindWorkerById(workers, selectedPartnerA), selectedPartnerA);
            ClearPartnerEffects(state, FindWorkerById(workers, spouseId), spouseId);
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

        private static bool OnExpeditionMap => NSMedieval.GlobalSaveController.CurrentVillageData?.IsSecondMap == true;

        internal void OnGameDay(long day)
        {
            if (!GameplayEnabled) return;
#if !REPRODUCTION_TEST
            if (runtimeState != null && day <= runtimeState.LastProcessedDay) return;
#endif
            // The expedition manager only holds the travelling party. The home
            // calendar owns all family rolls, including the first day back.
            if (OnExpeditionMap) return;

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

            object workerManager = NSMedieval.Manager.WorkerManager.Instance;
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
#if TREE_PREVIEW
            RunFeature("Family profiles", () => CaptureProfiles(state, workers));
            treeDirty = true;
#endif
            RunFeature("Mood events", () => ApplyMoodEvents(state, workers, (int)Math.Min(day, int.MaxValue)));
            SaveStateFile(statePath, state);
            int populationIncludingPregnancies = GetFamilyWorkers(workerManager).Count + CountPendingPregnancies(state);
            if (populationIncludingPregnancies >= PopulationCap.Value) return;

            List<ParentCandidate> eligibleFemales = new List<ParentCandidate>();
            List<ParentCandidate> eligibleMales = new List<ParentCandidate>();
            HashSet<string> pregnantFemales = new HashSet<string>(StringComparer.Ordinal);
            foreach (Pregnancy pregnancy in state.Pregnancies)
                if (!String.IsNullOrEmpty(pregnancy.MotherId)) pregnantFemales.Add(pregnancy.MotherId);

            foreach (object worker in workers)
            {
                ParentCandidate candidate = MakeCandidate(worker);
                if (candidate == null || state.HandledLosses.Contains(candidate.Id)) continue;
                if (candidate.BodyType == "Female" && InParentAgeRange(candidate.Age, MinimumFemalePregnancyAge.Value,
                    MaximumFemalePregnancyAge.Value) && CanStartPregnancy(pregnantFemales.Contains(candidate.Id),
                    nursingMotherIds.Contains(candidate.Id), PreventConceptionWhileNursing.Value)) eligibleFemales.Add(candidate);
                if (candidate.BodyType == "Male" && InParentAgeRange(candidate.Age, MinimumParentAge.Value,
                    MaximumFatherAge.Value)) eligibleMales.Add(candidate);
            }

            int before = state.Pregnancies.Count;
            if (eligibleFemales.Count == 0 || eligibleMales.Count == 0) return;
            var byId = new Dictionary<string,object>(StringComparer.Ordinal);
            foreach (object worker in workers) byId[GetStableWorkerId(worker)] = worker;
            foreach (var pair in DailyPairs(state, eligibleFemales, eligibleMales,
                (a,b) => HasRequiredMutualAffection(byId[a], byId[b]),
                PopulationCap.Value - populationIncludingPregnancies, DailyConceptionChance.Value,
                UnpairedDailyConceptionChance.Value, Random, filterCloseKin.Value))
                RecordPregnancy(state, workers, pair, day);
            if (state.Pregnancies.Count == before) return;
#if VG_WARDROBE
            // Conception happens after the daily visual pass. Schedule the first
            // transition now, even when the pregnancy lasts only one day.
            if (maternityOutfits.Value) ScheduleOutfits(state);
#endif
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
#if VG_NEXT
            if(inheritReligion.Value) newPregnancy.InheritedReligion=PickReligion(workers,newPregnancy);
#endif
            state.Pregnancies.Add(newPregnancy);
            pregnantIds.Add(mother.Id);
            Logger.LogInfo("A new pregnancy was recorded; due on in-game day " + newPregnancy.DueDay + ".");
        }

        private void ProcessDuePregnancies(SaveState state, string statePath, IList<object> workers)
        {
            if (OnExpeditionMap) return;
            int population = -1;
            for (int i = 0; i < state.Pregnancies.Count; i++)
            {
                Pregnancy pregnancy = state.Pregnancies[i];
                if (pregnancy.DueDay > state.LastProcessedDay) continue;
                if (pregnancy.Status == "processing")
                {
                    if (BirthWasRegistered(state, pregnancy, workers, NSMedieval.Manager.WorkerManager.WorkersEverywhere))
                    {
                        RestoreMotherWeight(pregnancy, workers);
                        EndWorkerEffect(FindWorkerById(workers, pregnancy.MotherId), "VG_PregnancyCombat");
                        pregnantIds.Remove(pregnancy.MotherId);
                        if (!state.FamilyLinks.Exists(link => link.ChildId == pregnancy.ChildId))
                            RecordBirthForParents(state, pregnancy, workers);
                        state.Pregnancies.RemoveAt(i--);
                        SaveStateFile(statePath, state);
                        continue;
                    }
                    pregnancy.Status = "pending";
                    pregnancy.ChildId = String.Empty;
                    SaveStateFile(statePath, state);
                }
                // Reconcile an interrupted birth even when the mother has left.
                // A new child must be spawned only in the mother's home roster.
                if (FindWorkerById(workers, pregnancy.MotherId) == null) continue;
                if (population < 0)
                    population = CombineRoster(new List<object>(workers), NSMedieval.Manager.WorkerManager.WorkersEverywhere).Count;
                if (population + CountPendingPregnancies(state) > PopulationCap.Value) continue;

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
                    population++;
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
                    // CreateWorker can have succeeded even when a later effect or journal write failed.
                    // Reconcile the ID against the roster next day before attempting another spawn.
                    if (String.IsNullOrEmpty(pregnancy.ChildId)) pregnancy.Status = "pending";
                    SaveStateFile(statePath, state);
                    Logger.LogError("Birth interrupted; will check the child ID before retrying: " + exception);
                    return;
                }
            }
        }

        private static bool BirthWasRegistered(SaveState state, Pregnancy pregnancy, IList<object> workers, IEnumerable everywhere)
        {
            string id = pregnancy.ChildId;
            if (String.IsNullOrEmpty(id)) return false;
            if (state.FamilyLinks.Exists(link => link.ChildId == id) || FindWorkerById(workers, id) != null ||
                state.HandledLosses.Contains(id)) return true;
            if (everywhere != null)
                foreach (var worker in everywhere)
                    if (GetStableWorkerId(worker) == id) return true;
            return false;
        }

        private object CreateSettler(Pregnancy pregnancy, IList<object> workers, Action<string> beforeSpawn)
        {
            Type generatorType = typeof(NSMedieval.WorkerGenerator);
            Type controllerType = typeof(NSMedieval.WorkerController);
            if (generatorType == null || controllerType == null) throw new InvalidOperationException("Game worker types were not found.");

            object generator = FindSingletonOrSceneObject(generatorType);
            object controller = FindSingletonOrSceneObject(controllerType);
            if (generator == null || controller == null) throw new InvalidOperationException("Worker generator or controller is unavailable.");

            Type bodyTypeEnum = typeof(NSMedieval.BodyType);
            Type pairType = typeof(NSMedieval.Model.SerializableIdValuePair);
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
#if VG_NEXT
            ApplyNewbornReligion(child as NSMedieval.State.HumanoidInstance,pregnancy,workers);
#endif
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

        private static readonly string[] WeddingMoods = { "VG_MarriageJoy", "VG_MarriageWarmth", "VG_MarriageUnease" };
        private void ClearPartnerEffects(SaveState state, object worker, string workerId)
        {
            foreach (string effect in WeddingMoods)
            {
                EndWorkerEffect(worker, effect);
                state.MoodEvents.RemoveAll(item => item.TargetId == workerId && item.EffectId == effect);
            }
            EndWorkerEffect(worker, "VG_PartnerNearbyJoy");
            state.SleepOverlaps.RemoveAll(item => item.WorkerId == workerId || item.SpouseId == workerId);
        }

        private void ApplyMarriageMood(SaveState state, object worker, string workerId, float affection, int day)
        {
            ClearPartnerEffects(state,worker,workerId);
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
                Type utils = typeof(NSMedieval.UI.Utils.LifeEventUtils);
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
                Type utils = typeof(NSMedieval.UI.Utils.LifeEventUtils);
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
            if (worker is NSMedieval.State.HumanoidInstance person)
                return person.UniqueId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            object id = worker.GetType().GetProperty("UniqueId", BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic)?.GetValue(worker);
            // Starting settlers can have negative unique IDs; they are valid game identities too.
            return id is int value ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : String.Empty;
        }

        private static object FindWorkerById(IList<object> workers, string id)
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
            object manager = NSMedieval.Manager.WorkerManager.Instance;
            if (manager == null) return;
            IList<object> workers = GetWorkers(manager);
#if VG_NEXT
            if (!OnExpeditionMap)
                RunFeature("Legacy infant care", () => RecoverLegacyCare(state,workers));
#endif
            if (!OnExpeditionMap)
                RunFeature("UpdateAcceleratedAging", () => UpdateAcceleratedAging(state, workers));
            RunFeature("ApplyPregnancyWeights", () => ApplyPregnancyWeights(state, workers));
            RunFeature("ApplyPregnancyCombatEffects", () => ApplyPregnancyCombatEffects(state, workers));
            RunFeature("ApplyRelationshipEffects", () => ApplyRelationshipEffects(state, workers));
#if !REPRODUCTION_TEST
            RunFeature("Family visuals", () => UpdateFamilyVisuals(state, workers));
#endif
            RunFeature("Divorce recovery", () => RecoverLegacyDivorceMood(state, workers));
#if TREE_PREVIEW
            RunFeature("Family profiles", () => CaptureProfiles(state, GetFamilyWorkers(manager)));
#endif
            RunFeature("Mood events", () => ApplyMoodEvents(state, workers, GetCurrentGameDay(state.LastProcessedDay)));
            SaveStateFile(statePath, state);
            settlementStatus += "，村民 " + workers.Count + "，亲子记录 " + state.FamilyLinks.Count +
                "，孕期记录 " + state.Pregnancies.Count;
            Logger.LogInfo("Family state loaded: " + Path.GetFileName(savePath) + " | " + settlementStatus);
            ReportStartup();
        }

        private static int GetCurrentGameDay(int fallback)
        {
            Type dateType = typeof(NSMedieval.WorldDate);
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

        internal void RestoreAgeBeforeBirthdayMessage(NSMedieval.State.HumanoidInstance child)
        {
            if (!GameplayEnabled || runtimeState == null || runtimeState.FamilyLinks.Count == 0) return;
            string childId = GetStableWorkerId(child);
            FamilyLink link = runtimeState.FamilyLinks.Find(item => item.ChildId == childId);
            if (link == null) return;
            int current = child.GetInfo().Age;
            var date = NSMedieval.WorldDate.Current;
            // Once this person reaches the native minimum, the game adds one
            // instead of clamping. Respect an anniversary we already applied
            // today. Never rewind an unrelated adult when loading a save.
            if (current >= 22 && date != null && date.DaysInYear > 0 &&
                link.BirthDay.HasValue && link.BirthDay.Value >= 0 && link.BirthDay.Value < date.DaysTotal &&
                (date.DaysTotal - link.BirthDay.Value) % date.DaysInYear == 0 &&
                runtimeState.Aging.TryGetValue(childId, out var record) && record != null)
            {
                long elapsed = (long)date.DaysTotal - record.LastAnniversary;
                if (elapsed == 0 && record.EffectiveAge >= 22 && current - 1 == record.EffectiveAge)
                {
                    ApplyRecordedAge(child, childId, current, record.EffectiveAge);
                    return;
                }
                // In the opposite order, Everyone ×4 can take a child from
                // 21 to 25. Native perks should see the final age as well.
                if (elapsed == date.DaysInYear && record.EffectiveAge >= 1 &&
                    agingMode.Value == AgingMode.Everyone &&
                    current == Math.Max(22, record.EffectiveAge + 1))
                {
                    int next = NextAge(record.EffectiveAge, agingMode.Value);
                    if (next > current)
                    {
                        ApplyRecordedAge(child, childId, current, next);
                        return;
                    }
                }
            }
            RestoreRecordedChildAge(child, link, current);
        }

        private int RestoreRecordedChildAge(NSMedieval.State.HumanoidInstance child, FamilyLink link, int age)
        {
            var date = NSMedieval.WorldDate.Current;
            if (date == null || date.DaysInYear <= 0) return age;
            long expectedAge;
            if (runtimeState?.Aging != null && runtimeState.Aging.TryGetValue(link.ChildId, out var record))
            {
                // A tracked 22 is a legitimate adult. Only undo the game's
                // minimum-age clamp if a younger, valid family record exists.
                if (age != 22) return age;
                expectedAge = ProjectChildAge(record, date.DaysTotal, date.DaysInYear, agingMode.Value);
            }
            else
            {
                long? birth = RecordedBirthDay(link, date.DaysInSeason);
                if (!birth.HasValue || birth.Value > date.DaysTotal) return age;
                expectedAge = 1 + (date.DaysTotal - birth.Value) / date.DaysInYear;
            }
            if (expectedAge < 1 || expectedAge >= 22 || age == expectedAge) return age;
            return ApplyRecordedAge(child, link.ChildId, age, (int)expectedAge);
        }

        private int ApplyRecordedAge(NSMedieval.State.HumanoidInstance child, string id, int age, int expectedAge)
        {
            try
            {
                SetChildAge(child, expectedAge);
                Logger.LogInfo("Corrected Mod child " + id + " age from " + age + " to " + expectedAge + " using family age data.");
                return expectedAge;
            }
            catch (Exception exception)
            {
                Logger.LogWarning("Could not correct age for child " + id + ": " + exception.GetBaseException().Message);
                return age;
            }
        }

        internal bool IsInfantInCare(object worker) => GameplayEnabled && infantsInCare.Contains(worker);

        private static long? RecordedBirthDay(FamilyLink link, int daysInSeason)
        {
            if (link.BirthDay.HasValue) return link.BirthDay;
            // Only older builds wrote an end date without the birth day.
            // Their deadline was two seasons after birth, even after this update.
            if (daysInSeason <= 0 || link.InfantCareUntilDay < 2L * daysInSeason) return null;
            return link.InfantCareUntilDay - 2L * daysInSeason;
        }

        private static void ShortenLegacyCare(FamilyLink link, long today, int daysInSeason)
        {
            if (link.InfantCareUntilDay <= 0) return;
            long? birth = RecordedBirthDay(link, daysInSeason);
            if (!birth.HasValue || birth.Value < 0 || birth.Value > today) return;
            long end = birth.Value + InfantCareDays;
            if (link.InfantCareUntilDay <= end) return;
            // Keep the original anchor so another load cannot subtract a second time.
            // This changes only the running settlement until the next successful save.
            link.BirthDay = birth;
            link.InfantCareUntilDay = end;
        }

        // The same phase drives both job admission and the speed modifier.
        private static string ChildWorkEffect(FamilyLink link, int age, long today)
        {
            if (link == null || age < 1 || age >= 10) return null;
            if (age >= 2) return "VG_ChildWork";
            return today < link.InfantCareUntilDay ? "VG_InfantCare" : "VG_ToddlerWork";
        }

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
                var date = NSMedieval.WorldDate.Current;
                if (isNursingAge) ShortenLegacyCare(link, date.DaysTotal, date.DaysInSeason);
                string workEffect = ChildWorkEffect(link, candidate?.Age ?? 0, date.DaysTotal);
                if (workEffect == "VG_InfantCare")
                {
                    infantsInCare.Add(child);
                    EndWorkerEffect(child, "VG_ToddlerWork");
                    StartWorkerEffect(child, "VG_InfantCare");
                }
                else
                {
                    EndWorkerEffect(child, "VG_InfantCare");
                    if (workEffect == "VG_ToddlerWork") StartWorkerEffect(child, "VG_ToddlerWork");
                    else EndWorkerEffect(child, "VG_ToddlerWork");
                }
                if (isChild && candidate.Age >= 2)
                    childApprentices[child] = link;
                if (workEffect == "VG_ChildWork")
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
                if (Array.IndexOf(WeddingMoods,moodEvent.EffectId)>=0 &&
                    String.IsNullOrEmpty(GetActiveSpouseId(state,moodEvent.TargetId)))
                {
                    EndWorkerEffect(FindWorkerById(workers,moodEvent.TargetId), moodEvent.EffectId);
                    state.MoodEvents.RemoveAt(i);
                    continue;
                }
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

        private static readonly FieldInfo ActiveStartTime = typeof(NSMedieval.StatsSystem.ActiveEffectorInfo)
            .GetField("startTime", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private void StartWorkerEffect(object worker, string effectId)
        {
            var stats=GetWorkerStats(worker);
            if (stats==null || stats.IsEffectorActive(effectId) || !RuntimeEffectRegistry.EnsureRegistered()) return;
            try { stats.StartEffector(effectId, 1f, false, 0, String.Empty); }
            catch (Exception exception) { Logger.LogWarning("Could not start " + effectId + ": " + exception.Message); }
        }

        private void EndWorkerEffect(object worker, string effectId)
        {
            var stats=GetWorkerStats(worker);
            if (stats==null || !stats.IsEffectorActive(effectId)) return;
            try
            {
                // Expire only our own timed effect before asking the game to reverse its modifiers.
                if (effectId.StartsWith("VG_", StringComparison.Ordinal) && ActiveStartTime!=null)
                {
                    var active=stats.GetActiveEffectors();
                    for(int i=0;i<active.Count;i++)
                    {
                        var entry=active[i];
                        if (entry.Name!=effectId || entry.Blueprint==null) continue;
                        object boxed=entry;
                        ActiveStartTime.SetValue(boxed, NSMedieval.WorldDate.Current.MinutesTotal -
                            (long)Math.Ceiling(entry.Blueprint.Duration) - 1L);
                        active[i]=(NSMedieval.StatsSystem.ActiveEffectorInfo)boxed;
                        break;
                    }
                }
                stats.EndEffector(effectId);
            }
            catch (Exception exception) { Logger.LogWarning("Could not end " + effectId + ": " + exception.Message); }
        }

        private static NSMedieval.StatsSystem.StatsInstance GetWorkerStats(object worker) =>
            (worker as NSMedieval.State.HumanoidInstance)?.Stats;

        private static bool AddFamilyLink(SaveState state, string motherId, string fatherId, string childId)
        {
            foreach (FamilyLink existing in state.FamilyLinks)
                if (String.Equals(existing.ChildId, childId, StringComparison.Ordinal)) return false;
            state.FamilyLinks.Add(NewbornLink(motherId, fatherId, childId, NSMedieval.WorldDate.Current.DaysTotal));
            return true;
        }

        private static FamilyLink NewbornLink(string motherId, string fatherId, string childId, long birthDay)
        {
            return new FamilyLink
            {
                ChildId = childId,
                MotherId = motherId,
                ParentIds = new List<string> { motherId, fatherId },
                BirthDay = birthDay,
                InfantCareUntilDay = birthDay + InfantCareDays
            };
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
            return MeetsAffection(firstToSecond, secondToFirst, required);
        }

        private float GetAffectionTowards(object fromWorker, object targetWorker)
        {
            if (!(fromWorker is NSMedieval.State.CreatureBase source) ||
                !(targetWorker is NSMedieval.State.CreatureBase target)) return Single.MinValue;
            try { return source.GetAffectionTowards(target); }
            catch (Exception exception)
            {
                if (!affectionApiWarningLogged)
                {
                    affectionApiWarningLogged=true;
                    Logger.LogWarning("Could not read the mutual affection value: "+exception.Message);
                }
                return Single.MinValue;
            }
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
#if TREE_PREVIEW
            CaptureProfile(state, worker, reason);
#endif
            object manager = NSMedieval.Manager.WorkerManager.Instance;
            IList<object> workers = manager == null ? new List<object>() : GetWorkers(manager);
            InterruptPregnancyForMother(state, path, workers, id);
            if (state.HandledLosses.Contains(id)) return;

            foreach (Relationship relationship in state.Relationships)
            {
                if (relationship.Ended || (relationship.PersonA != id && relationship.PersonB != id)) continue;
                relationship.Ended = true;
                relationship.EndReason = reason;
                string survivorId = relationship.PersonA == id ? relationship.PersonB : relationship.PersonA;
                ClearPartnerEffects(state,FindWorkerById(workers,survivorId),survivorId);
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
#if VG_WARDROBE
            if(Int32.TryParse(id,out int lostId)) ForgetOutfit(lostId);
#endif
#if TREE_PREVIEW
            treeDirty = true;
#endif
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
#if VG_WARDROBE
                if(Int32.TryParse(motherId,out int visualId)) ForgetOutfit(visualId);
#elif VG_NEXT
                if(Int32.TryParse(motherId,out int visualId)) ForgetPregnancyMesh(visualId);
#endif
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
            if (!(worker is NSMedieval.State.HumanoidInstance person) || !person.IsWorker()) return null;
            var info=person.GetInfo();
            if (info==null) return null;
            var character=person.GetCharacterInfo();
            return new ParentCandidate { Id = GetStableWorkerId(person), Age = info.Age,
                BodyType = info.BodyType.ToString(), LastName = character?.LastName ?? String.Empty,
                WeightCoefficient = character?.WeightCoefficient ?? 0f, HasWeightCoefficient = character!=null };
        }

        private IList<object> GetFamilyWorkers(object workerManager)
        {
            return CombineRoster(GetWorkers(workerManager), NSMedieval.Manager.WorkerManager.WorkersEverywhere);
        }

        private static IList<object> CombineRoster(IList<object> workers, IEnumerable everywhere)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object worker in workers) ids.Add(GetStableWorkerId(worker));
            if (everywhere != null)
                foreach (var worker in everywhere)
                    if (worker != null && ids.Add(GetStableWorkerId(worker))) workers.Add(worker);
            return workers;
        }

        private IList<object> GetWorkers(object workerManager)
        {
            var workers=(workerManager as NSMedieval.Manager.WorkerManager)?.AllWorkers;
            var result=new List<object>(workers?.Count??0);
            if (workers!=null)
                foreach(var worker in workers.Keys)
                    if(worker!=null) result.Add(worker);
            return result;
        }

        private object FindSingletonOrSceneObject(string typeName)
        {
            Type type = typeof(NSMedieval.State.HumanoidInstance).Assembly.GetType(typeName);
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

#if VG_NEXT
        private string familyReadNotice;
#endif

        private bool TryLoadState(out SaveState state, out string statePath, out string savePath)
        {
            state = null;
            statePath = null;
            savePath = null;
            var village=NSMedieval.GlobalSaveController.CurrentVillageData;
            if (village==null) return false;
            savePath=NSMedieval.GlobalSaveController.GetCurrentSaveFilePath();

            if (String.IsNullOrEmpty(savePath)) return false;
#if REPRODUCTION_TEST
            if (!IsReproductionTestSave(savePath)) return false;
#endif

            if (ReferenceEquals(failedStateVillage, village)) return false;
            if (!String.Equals(savePath, cachedSavePath, StringComparison.OrdinalIgnoreCase))
            {
                cachedStatePath = GetStatePath(savePath);
                cachedSavePath = savePath;
            }
            statePath = cachedStatePath;
            if (ReferenceEquals(runtimeVillage, village) && runtimeState != null)
            {
                state = runtimeState;
                return true;
            }
            try
            {
                string pending=PendingFamily(savePath,statePath);
                if (pending==null && !File.Exists(statePath)) RestoreFamily(savePath, statePath);
                if (pending!=null || File.Exists(statePath))
                {
                    string json = File.ReadAllText(pending??statePath);
                    state = ParseFamily(json);
#if VG_NEXT
                    if(pending!=null)
                    {
                        familyReadNotice = "已从匹配此存档的备份读取家庭记录。建议另存到新槽位。";
                        settlementStatus += "，已恢复匹配的家庭快照";
                    }
#endif
                    if(pending!=null) Logger.LogWarning("Recovered matching family snapshot for "+Path.GetFileName(savePath)+". Existing family files left intact.");
                    ArchiveFamily(savePath, statePath, json);
                }
            }
            catch (Exception exception)
            {
                failedStateVillage = village;
#if VG_NEXT
                familyReadNotice = "无法安全读取家庭记录。已暂停此聚落的家庭写入。请保留当前存档，检查日志并使用配套备份。";
                settlementStatus = familyReadNotice;
                compactSettingsOpen = true;
                compactFamilyOpen = false;
                compactSettingsScroll = Vector2.zero;
                ReportStartup();
#endif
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

#if !REPRODUCTION_TEST
        // A trip to a second map serializes the village in RAM. Carry its family
        // data along just for this transition. A manual reload of the same slot
        // must always read its saved snapshot, even after an interrupted trip.
        private SaveState travellingFamily;
        private string travellingSlot;
        private bool travellingFromField;

        internal void BeginSettlementReload(bool reload)
        {
            ReloadingSettlement = reload;
            travellingFamily = null;
            travellingSlot = null;
            if (!reload || !GameplayEnabled || runtimeState == null) return;
            try
            {
                if (!ReferenceEquals(runtimeVillage,NSMedieval.GlobalSaveController.CurrentVillageData) ||
                    !NSMedieval.GlobalSaveController.Instance.IsSecondMapTransition) return;
                travellingSlot = Path.GetFullPath(NSMedieval.GlobalSaveController.GetCurrentSaveFilePath());
                travellingFromField = OnExpeditionMap;
                travellingFamily = runtimeState;
            }
            catch(Exception e) { Logger.LogWarning("Cannot identify the family for a map change: "+e.Message); }
        }

        private void FinishSettlementReload()
        {
            if (travellingFamily == null) return;
            try
            {
                var destination = NSMedieval.GlobalSaveController.CurrentVillageData;
                if (destination == null || destination.IsSecondMap == travellingFromField ||
                    !String.Equals(travellingSlot, Path.GetFullPath(NSMedieval.GlobalSaveController.GetCurrentSaveFilePath()),
                        StringComparison.OrdinalIgnoreCase)) return;
                runtimeVillage = destination;
                runtimeState = travellingFamily;
                Logger.LogInfo("Family state retained across map change to " + (destination.IsSecondMap ? "expedition." : "home."));
            }
            catch(Exception e) { Logger.LogWarning("Cannot match the family after a map change: "+e.Message); }
            finally { travellingFamily = null; travellingSlot = null; }
        }
#endif

        internal void ResetRuntimeState()
        {
            familyTreePerson = null;
#if TREE_PREVIEW
            plan = null;
            formerPartners.Clear();
            treeDirty = false;
#endif
            familyTreeRows.Clear();
            RunFeature("Clear visuals", ClearFamilyVisuals);
#if REPRODUCTION_TEST
            originalTestScales.Clear();
            testBellyObjects.Clear();
            testSceneReady = false;
#endif
            failedStateVillage = null;
#if VG_NEXT
            familyReadNotice = null;
#endif
            runtimeState = null;
            infantsInCare.Clear();
            childApprentices.Clear();
            nursingMotherIds.Clear();
            runtimeVillage = null;
            activeSavePath = String.Empty;
            pregnantIds.Clear();
            marriageBlock = null;
            selectedPartnerA = String.Empty;
            selectedPartnerB = String.Empty;
#if !REPRODUCTION_TEST
            FinishSettlementReload();
#endif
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

        internal long SnapshotSequence { get; private set; }
        private string lastSnapshotSave;
        internal void SnapshotManualSave(string path, long before)
        {
            if (!GameplayEnabled || runtimeState == null || String.IsNullOrEmpty(path) || !File.Exists(path)) return;
            // ZipSave normally runs inside SaveCurrentVillage. Only suppress a successful
            // write for this exact path within that call, never a later overwrite.
            if (before!=SnapshotSequence && String.Equals(lastSnapshotSave,Path.GetFullPath(path),
                    StringComparison.OrdinalIgnoreCase)) return;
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

        private static string CommitSnapshot(string path, SaveState state)
        {
            string json = JsonConvert.SerializeObject(state, Formatting.Indented);
            CommitFamilyJson(path,json);
            return json;
        }

        private static void CommitFamilyJson(string path,string json)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, json);
                if (File.Exists(path)) File.Replace(temporaryPath, path, null);
                else File.Move(temporaryPath, path);
            }
            finally { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
        }

        private void WriteStateSnapshot(string savePath, SaveState state)
        {
            try
            {
                string path = GetStatePath(savePath);
                string json = JsonConvert.SerializeObject(state,Formatting.Indented);
#if VG_NEXT
                string staging = StageFamily(savePath,path,json,out string archive);
                try
                {
#endif
                try { CommitFamilyJson(path,json); }
                catch(Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if(!TryPreserveSnapshot(savePath,path,json)) throw;
                    lastSnapshotSave=Path.GetFullPath(savePath);
                    SnapshotSequence++;
                    return;
                }
                lastSnapshotSave=Path.GetFullPath(savePath);
                SnapshotSequence++;
                Logger.LogInfo("Reproduction snapshot saved for " + Path.GetFileName(savePath));
#if VG_NEXT
                if(staging!=null) PublishStage(staging,archive,savePath);
                else ArchiveFamily(savePath,path,json);
                }
                finally { DiscardStage(staging); }
#else
                ArchiveFamily(savePath, path, json);
#endif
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
#if TREE_PREVIEW
            public Dictionary<string, FamilyProfile> Profiles = new Dictionary<string, FamilyProfile>();
#else
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public Newtonsoft.Json.Linq.JObject Profiles { get; set; }
#endif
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
#if VG_NEXT
            public float? InheritedReligion;
#endif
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
            Type panel = typeof(NSMedieval.UI.WorkerSocialExtraPanel);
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

    // Both supported versions build a notification and permanent life log
    // between SetAge and HandleBirthdayPerk. Only intercept this one call site,
    // leaving every other native age assignment and localization path alone.
    [HarmonyPatch(typeof(NSMedieval.State.HumanoidInstance), "OnChangeDate")]
    internal static class ChildBirthdayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var body = new List<CodeInstruction>(instructions);
            var setAge = AccessTools.Method(typeof(NSMedieval.Model.CreatureInfoBase), "SetAge", new[] { typeof(int) });
            int hit = setAge == null ? -1 : body.FindIndex(i => i.Calls(setAge));
            int message = body.FindIndex(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, "general_birthday_today"));
            if (hit < 0 || message <= hit || body.FindLastIndex(i => i.Calls(setAge)) != hit)
                throw new MissingMethodException("Expected a single birthday SetAge call before the birthday notification.");
            body.Insert(hit + 1, new CodeInstruction(OpCodes.Ldarg_0));
            body.Insert(hit + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ChildBirthdayPatch), nameof(AfterAge))));
            return body;
        }

        private static void AfterAge(NSMedieval.State.HumanoidInstance person) =>
            Plugin.Instance?.RestoreAgeBeforeBirthdayMessage(person);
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

#if !REPRODUCTION_TEST
    // The game also binds bare F7 to the zone menu, and dispatches it even with Ctrl.
    // Suppress just the overlapping chord while our menu can actually receive it.
    [HarmonyPatch(typeof(NSMedieval.Manager.KeybindingManager),"ExecuteKeybindingEvent",new[]{typeof(KeyCode)})]
    internal static class MenuShortcutPatch
    {
        private static bool Prefix(KeyCode __0)
        {
            if((__0!=KeyCode.F7 && __0!=KeyCode.F8) || Plugin.Instance?.CanUseShortcut(__0)!=true) return true;
            try { return !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl); }
            catch(InvalidOperationException) { return true; }
        }
    }

    // Reloading a settlement briefly activates HomeScene. It must not reset the player's
    // explicit switch or open the main-menu panel over the loading screen.
    [HarmonyPatch]
    internal static class SettlementReloadPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var manager=typeof(NSMedieval.Controllers.AddressableSceneLoadingManager);
            yield return AccessTools.Method(manager,"ReloadMainScene",Type.EmptyTypes);
            yield return AccessTools.Method(manager,"LoadHomeScene",Type.EmptyTypes);
        }
        private static void Prefix(MethodBase __originalMethod)
        {
            if (Plugin.Instance!=null) Plugin.Instance.BeginSettlementReload(__originalMethod.Name=="ReloadMainScene");
        }
    }
#endif

    [HarmonyPatch]
    internal static class WorldTimeTickPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = typeof(NSMedieval.WorldTimeManager);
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
#if VG_WARDROBE
                plugin.RefreshOutfitsIfDue();
#endif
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
            Type type = typeof(NSMedieval.Manager.WorkerManager);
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
            Type type = typeof(NSMedieval.State.ZipSaveData);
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

        private static void Prefix(out long __state) => __state=Plugin.Instance?.SnapshotSequence ?? 0;

        private static void Postfix(object __result,long __state)
        {
            if (__result == null) return;
            try
            {
                string path = Convert.ToString(AccessTools.Property(__result.GetType(), "FilePath")?.GetValue(__result));
                Plugin.Instance?.SnapshotManualSave(path,__state);
            }
            catch (Exception exception) { Plugin.Instance?.LogPatchError("Manual save snapshot failed: " + exception); }
        }
    }

    [HarmonyPatch]
    internal static class PregnancyCombatPatch
    {
        private static MethodBase TargetMethod()
        {
            Type type = typeof(NSMedieval.State.HumanoidInstance);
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
            Type type = typeof(NSMedieval.State.HumanoidInstance);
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
            Type type = typeof(NSMedieval.WorkerController);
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
