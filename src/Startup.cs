using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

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
