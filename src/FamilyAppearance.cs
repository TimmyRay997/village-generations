using System;
using System.Collections.Generic;
using NSMedieval;
using NSMedieval.State;
using NSMedieval.Types;
using NSMedieval.UI.Statistic;
using NSMedieval.View;
using UnityEngine;
using HarmonyLib;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
#if !VG_WARDROBE
        private sealed class PregnancyMesh
        {
            public SkinnedMeshRenderer Renderer;
            public Mesh Original;
            public Mesh Modified;
            public int Stage;
#if VG_NEXT
            public GameObject Cloth;
#endif

            public void Restore()
            {
#if VG_NEXT
                if (Cloth != null)
                {
                    Cloth.SetActive(false);
                    UnityEngine.Object.Destroy(Cloth);
                }
#endif
                if (Renderer != null && Renderer.sharedMesh == Modified) Renderer.sharedMesh = Original;
                if (Modified != null) UnityEngine.Object.Destroy(Modified);
            }
        }

        private readonly Dictionary<int, PregnancyMesh> pregnancyMeshes = new Dictionary<int, PregnancyMesh>();
        private readonly HashSet<int> visiblePregnancies = new HashSet<int>();
        private readonly List<int> stalePregnancies = new List<int>();
#endif
        private readonly Dictionary<Transform, Vector3> childScales = new Dictionary<Transform, Vector3>();
        private readonly HashSet<int> adultAgeReported = new HashSet<int>();
        private readonly HashSet<Transform> visibleChildren = new HashSet<Transform>();
        private readonly List<Transform> staleChildren = new List<Transform>();
        private bool visualWarningLogged;

        private void UpdateFamilyVisuals(SaveState state, IList<object> workers)
        {
            var village = GlobalSaveController.CurrentVillageData;
            if (village == null || !ReferenceEquals(village, runtimeVillage)) return;
#if VG_WARDROBE
            ScheduleOutfits(state);
            if (state.Pregnancies.Count == 0 && state.FamilyLinks.Count == 0 &&
                outfits.Count == 0 && childScales.Count == 0) return;
            visibleOutfits.Clear();
#else
            if (state.Pregnancies.Count == 0 && state.FamilyLinks.Count == 0 &&
                pregnancyMeshes.Count == 0 && childScales.Count == 0) return;

            visiblePregnancies.Clear();
#endif
            visibleChildren.Clear();
            try
            {
                foreach (object settler in workers)
                {
                    if (!(settler is HumanoidInstance worker)) continue;
                    string id = worker.UniqueId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var link = state.FamilyLinks.Find(item => item.ChildId == id);
                    int age = worker.GetInfo().Age;
                    if (link != null && age < 16 && worker.GetAgentView<HumanoidView>() is HumanoidView childView && childView != null)
                    {
                        // This root moves the live skinned mesh and its bones together, including equipped parts.
                        ApplyChildHeight(childView.transform, worker.UniqueId, age);
                        if (age < 15) HideChildFacialHair(childView.BodyPreview);
                    }
                    else if (link != null && age >= 16 && adultAgeReported.Add(worker.UniqueId))
                    {
                        Logger.LogInfo("Family appearance: worker " + id + " has stored age " + age + "; keeping adult scale.");
                    }

                    var pregnancy = state.Pregnancies.Find(item => item.MotherId == id);
#if VG_WARDROBE
                    if ((pregnancy != null || (link != null && age < 16)) && !state.HandledLosses.Contains(id))
                        UpdateOutfit(worker, link != null ? age : 16, pregnancy);
#else
                    if (pregnancy != null) ApplyPregnancyMesh(worker, pregnancy, village.DateAndTime.DaysTotal);
#endif
                }
            }
            catch (Exception exception)
            {
                if (!visualWarningLogged)
                {
                    visualWarningLogged = true;
                    Logger.LogWarning("Family appearance update failed: " + exception.GetBaseException().Message);
                }
            }

#if VG_WARDROBE
            PruneOutfits();
#else
            stalePregnancies.Clear();
            foreach (int id in pregnancyMeshes.Keys)
                if (!visiblePregnancies.Contains(id)) stalePregnancies.Add(id);
            foreach (int id in stalePregnancies)
            {
                pregnancyMeshes[id].Restore();
                pregnancyMeshes.Remove(id);
            }
#endif

            staleChildren.Clear();
            foreach (var entry in childScales)
                if (entry.Key == null || !visibleChildren.Contains(entry.Key)) staleChildren.Add(entry.Key);
            foreach (Transform model in staleChildren)
            {
                if (model != null) model.localScale = childScales[model];
                childScales.Remove(model);
            }
        }

        private void ApplyChildHeight(Transform model, int workerId, int age)
        {
            visibleChildren.Add(model);
            if (!childScales.TryGetValue(model, out Vector3 initial))
            {
                initial = model.localScale;
                childScales.Add(model, initial);
                Logger.LogInfo("Family appearance: scaling live worker " + workerId + " at age " + age + ".");
            }
#if VG_NEXT
            // Both rigs share the same child growth curve. Preserve native aspect
            // ratio and restore each person's original scale when they turn 16.
            float target = Mathf.Lerp(0.56f, 0.84f, (age - 1f) / 14f);
            float factor = initial.y > 0.001f ? target / initial.y : 1f;
#else
            float factor = Mathf.Lerp(0.65f, 1f, (age - 1f) / 15f);
#endif
            Vector3 scale = initial * factor;
            if ((model.localScale - scale).sqrMagnitude > 0.000001f) model.localScale = scale;
        }

        private static void HideChildFacialHair(HumanoidBodyPreview preview)
        {
            var parts = preview?.BodyParts;
            if (parts == null) return;
            for (int i = 2; i < 4 && i < parts.Count; i++)
                if (parts[i] != null && parts[i].gameObject.activeSelf) parts[i].gameObject.SetActive(false);
        }

#if !VG_WARDROBE
        private void ApplyPregnancyMesh(HumanoidInstance worker, Pregnancy pregnancy, long day)
        {
#if VG_NEXT
            if(!summerBump.Value) return;
#endif
            long beginning = pregnancy.BeganDay ?? (pregnancy.LatePregnancyDay.HasValue
                ? 2L * pregnancy.LatePregnancyDay.Value - pregnancy.DueDay
                : pregnancy.DueDay - Math.Max(1, GestationDays.Value));
            long length = Math.Max(1L, pregnancy.DueDay - beginning);
            long elapsed = day - beginning;
            int stage = elapsed * 3 >= length * 2 ? 2 : elapsed * 3 >= length ? 1 : 0;
            if (stage == 0 || !WearsSummerClothes(worker)) return;
            var view = worker.GetAgentView<HumanoidView>();
            if (view == null) return;

            int id = worker.UniqueId;
            visiblePregnancies.Add(id);
            if (pregnancyMeshes.TryGetValue(id, out PregnancyMesh current))
            {
                if (current.Stage == stage && current.Renderer != null && current.Renderer.gameObject.activeInHierarchy &&
#if VG_NEXT
                    (current.Cloth!=null ? current.Renderer.sharedMesh==current.Original :
                        current.Renderer.sharedMesh==current.Modified)) return;
#else
                    current.Renderer.sharedMesh == current.Modified) return;
#endif
                current.Restore();
                pregnancyMeshes.Remove(id);
            }

            foreach (var renderer in view.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                Mesh original = renderer.sharedMesh;
#if VG_NEXT
                if (renderer.name != "Female" || original == null) continue;
                if(!original.isReadable)
                {
                    PregnancyMesh cloth=CreateSummerCloth(renderer,view.transform,stage);
                    if(cloth!=null) pregnancyMeshes[id]=cloth;
                    break;
                }
#else
                if (renderer.name != "Female" || original == null || !original.isReadable) continue;
#endif
                Mesh modified = ShapeAbdomen(original, renderer.transform, view.transform, stage);
                if (modified == null) continue;
                renderer.sharedMesh = modified;
                pregnancyMeshes[id] = new PregnancyMesh { Renderer = renderer, Original = original, Modified = modified, Stage = stage };
                break;
            }
        }

        private static bool WearsSummerClothes(HumanoidInstance worker)
        {
            bool summerClothes = false;
            var equipment = worker.GetEquipment();
            if (equipment == null) return false;
            foreach (var item in equipment)
            {
                var blueprint = item?.Blueprint;
                if (blueprint == null) continue;
                if ((blueprint.EquipmentSlots & EquipmentSlotType.BodyArmor) != 0) return false;
                string itemId=blueprint.GetID();
                if ((blueprint.EquipmentSlots & EquipmentSlotType.Body) != 0 &&
                    (itemId == "summer_clothes" || (itemId!=null && itemId.EndsWith("_summer_clothes",StringComparison.Ordinal))))
                    summerClothes = true;
            }
            return summerClothes;
        }

        private static Mesh ShapeAbdomen(Mesh original, Transform renderer, Transform view, int stage)
        {
            // Deform the mesh in its rest space once per stage. The original weights continue to drive animation.
            Vector3 forward = renderer.InverseTransformDirection(view.forward).normalized;
            Vector3 up = renderer.InverseTransformDirection(view.up).normalized;
            Vector3 right = renderer.InverseTransformDirection(view.right).normalized;
            Bounds bounds = original.bounds;
            Vector3 e = bounds.extents;
            float halfHeight = Vector3.Dot(new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)), e);
            float halfDepth = Vector3.Dot(new Vector3(Mathf.Abs(forward.x), Mathf.Abs(forward.y), Mathf.Abs(forward.z)), e);
            if (halfHeight < 0.01f || halfDepth < 0.01f) return null;
            Vector3 center = bounds.center + up * (halfHeight * 0.02f);
            float bulge = halfHeight * (stage == 1 ? 0.12f : 0.23f);
            Vector3[] vertices = original.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 relative = vertices[i] - center;
                float x = Vector3.Dot(relative, right) / (halfHeight * 0.25f);
                float y = Vector3.Dot(relative, up) / (halfHeight * 0.23f);
                float front = Mathf.SmoothStep(0f, 1f, Vector3.Dot(relative, forward) / halfDepth + 0.2f);
                float falloff = Mathf.Clamp01(1f - x * x - y * y) * front;
                vertices[i] += forward * (bulge * falloff * falloff);
            }
            Mesh result = UnityEngine.Object.Instantiate(original);
            result.name = "VG_PregnancySummerClothes";
            result.vertices = vertices;
            result.RecalculateNormals();
            result.RecalculateBounds();
            return result;
        }

#endif
        private void ClearFamilyVisuals()
        {
#if VG_WARDROBE
            ClearOutfits();
#else
#if VG_NEXT
            wardrobePending.Clear();
#endif
            foreach (var entry in pregnancyMeshes.Values) entry.Restore();
            pregnancyMeshes.Clear();
#endif
            foreach (var entry in childScales)
                if (entry.Key != null) entry.Key.localScale = entry.Value;
            childScales.Clear();
            adultAgeReported.Clear();
        }

        private void RecordVillageBirth(string childName, Pregnancy pregnancy, IList<object> workers)
        {
            try
            {
                var village = GlobalSaveController.CurrentVillageData;
                if (village?.HistoryEntries == null) return;
                var history = HistoricalRecordsManager.Instance;
                string date = history == null ? null :
                    AccessTools.Method(typeof(HistoricalRecordsManager), "GetDateString")?.Invoke(history, null) as string;
                string mother = GetBirthParentName(pregnancy.MotherName, pregnancy.MotherId, workers);
                string father = GetBirthParentName(pregnancy.FatherName, pregnancy.FatherId, workers);
                string details = "「" + childName + "」出生了。母亲：" + mother + "。父亲：" + father + "。";
                village.HistoryEntries.Add(new HistoryEntry(village.HistoryEntries.Count, "家庭", "新生儿出生了", details,
                    date ?? ("第 " + village.DateAndTime.DaysTotal + " 天")));
                BlackBarMessageController.Instance?.ShowBlackBarMessage("新生儿出生了：「" + childName + "」");
            }
            catch (Exception exception)
            {
                Logger.LogWarning("Could not announce village birth: " + exception.GetBaseException().Message);
            }
        }
    }
}
