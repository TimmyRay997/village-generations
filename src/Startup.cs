using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private readonly HashSet<string> unavailableFeatures = new HashSet<string>();
        private bool autoEnable;
        private bool hideControls;
        private bool settlementLoaded;
        private bool? menuChoice;
        private GameObject controlsHost;
        private RectTransform launcherHit, panelHit;
        private int lastUiWidth, lastUiHeight, lastUiMode=-1;
        private string menuStatus = "等待主菜单";
        private string settlementStatus = "尚未读档";
        private string gameVersion;
        private int installedPatches;

        private void ReportStartup()
        {
            try
            {
                string path = Path.Combine(BepInEx.Paths.ConfigPath, "VillageGenerations-diagnostics.txt");
                File.WriteAllLines(path, new[] {
                    "聚落世代 " + PluginVersion + " | 游戏 " + gameVersion + " | Unity " + Application.unityVersion,
                    "自动启用 AutoEnable=" + autoEnable + " | 隐藏界面 HideControls=" + hideControls,
                    "已注册补丁组 " + installedPatches + " | 异常项 " +
                        (unavailableFeatures.Count == 0 ? "无" : String.Join(", ", unavailableFeatures)),
                    "菜单 " + menuStatus + " | 分辨率 " + Screen.width + "x" + Screen.height,
                    "聚落 " + settlementStatus,
                    "按钮缺失时，退出游戏，在 local.villagegenerations.goingmedieval.cfg 的 [General] 下设置 AutoEnable = true，重启后再读档。"
                }, Encoding.UTF8);
            }
            catch (Exception error) { Logger.LogWarning("Diagnostics unavailable: " + error.Message); }
        }

        private void RunFeature(string name, Action action)
        {
            if (unavailableFeatures.Contains(name)) return;
            try { action(); }
            catch (Exception error)
            {
                unavailableFeatures.Add(name);
                Logger.LogError(name + " failed and was disabled for this session: " + error);
                ReportStartup();
            }
        }

#if !REPRODUCTION_TEST
        private void StartControls()
        {
            if (hideControls)
            {
                menuStatus = "已按配置关闭界面";
                return;
            }
            SceneManager.sceneLoaded += OnControlsSceneLoaded;
            EnsureControlsHost();
        }

        private void OnControlsSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RunFeature("Controls", EnsureControlsHost);
        }

        private void EnsureControlsHost()
        {
            if (controlsHost != null) return;
            controlsHost = new GameObject("Village Generations controls");
            DontDestroyOnLoad(controlsHost);
            controlsHost.AddComponent<VillageGenerationsMenu>().Owner = this;
        }

        // The game's GuiInputListener raycasts the UI layer. IMGUI alone is invisible
        // to it, so a click on a family card would also select the wall behind it.
        private static RectTransform MakeHitArea(Transform parent,string name)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));
            go.layer=LayerMask.NameToLayer("UI");
            var area=(RectTransform)go.transform;
            area.SetParent(parent,false);
            area.anchorMin=area.anchorMax=area.pivot=new Vector2(0,1);
            var image=go.GetComponent<Image>();
            image.color=Color.clear;
            image.raycastTarget=true;
            return area;
        }

        private void UpdateInputBounds()
        {
            int width=Screen.width,height=Screen.height;
            bool visible=!ReloadingSettlement && width>=600 && height>=400 && (!settlementLoaded || settlementEnabled) &&
                !unavailableFeatures.Contains("Menu drawing");
            int mode=!visible ? 0 : !compactSettingsOpen ? 1 : 2;
#if TREE_PREVIEW
            if(mode==2 && settlementLoaded && compactFamilyOpen && familyTreePerson!=null) mode=3;
#endif
            if(lastUiWidth==width && lastUiHeight==height && lastUiMode==mode && launcherHit!=null) return;
            if(launcherHit==null)
            {
                var canvas=new GameObject("Village Generations input",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
                canvas.transform.SetParent(controlsHost.transform,false);
                var overlay=canvas.GetComponent<Canvas>();
                overlay.renderMode=RenderMode.ScreenSpaceOverlay;
                overlay.sortingOrder=32766;
                launcherHit=MakeHitArea(canvas.transform,"Menu");
                launcherHit.anchoredPosition=new Vector2(20,-72);
                launcherHit.sizeDelta=new Vector2(185,42);
                panelHit=MakeHitArea(canvas.transform,"Panel");
                panelHit.anchoredPosition=new Vector2(20,-120);
            }
            lastUiMode=mode; lastUiWidth=width; lastUiHeight=height;
            launcherHit.gameObject.SetActive(mode!=0);
            panelHit.gameObject.SetActive(mode>=2);
            if(mode>=2) panelHit.sizeDelta=mode==3?
                new Vector2(Math.Min(width-40,1140),Math.Min(height-140,680)):
                new Vector2(470,Math.Min(height-140,650));
        }

        internal void RenderControls()
        {
            if (unavailableFeatures.Contains("Menu drawing")) return;
            try { DrawMainControls(); }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                unavailableFeatures.Add("Menu drawing");
                Logger.LogError("Menu drawing failed: " + error);
                ReportStartup();
            }
        }
#endif
    }
}
