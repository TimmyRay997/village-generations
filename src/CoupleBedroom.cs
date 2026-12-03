using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Reflection;
using HarmonyLib;
using NSMedieval;
using NSMedieval.BuildingComponents;
using NSMedieval.Goap;
using NSMedieval.Goap.Goals;
using NSMedieval.Production;
using NSMedieval.Repository;
using NSMedieval.RoomDetection;
using NSMedieval.State;
using NSMedieval.StatsSystem;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        // A room is exclusive only when exactly two regular beds belong to this couple,
        // with no guest beds or extra occupants' beds.
        private bool TryGetCoupleBedroom(HumanoidInstance worker, out HumanoidInstance spouse, out Room room)
        {
            spouse = null;
            room = worker == null ? null : worker.Room;
            if (!GameplayEnabled || room == null || room.HasDisposed || !room.HasRoofs ||
                !TryLoadState(out SaveState state, out _, out _)) return false;
            string spouseId = GetActiveSpouseId(state, GetStableWorkerId(worker));
            if (String.IsNullOrEmpty(spouseId)) return false;
            object manager = FindSingletonOrSceneObject("NSMedieval.Manager.WorkerManager");
            spouse = manager == null ? null : FindWorkerById(GetWorkers(manager), spouseId) as HumanoidInstance;
            return spouse != null && IsExclusiveCoupleBedroom(room, worker, spouse);
        }

        internal Room FindCoupleRoleBedroom(RoomDetection detection, HumanoidInstance worker)
        {
            if (!GameplayEnabled || worker == null || runtimeState == null ||
                !ReferenceEquals(runtimeVillage, GlobalSaveController.CurrentVillageData)) return null;
            string spouseId = GetActiveSpouseId(runtimeState, GetStableWorkerId(worker));
            if (String.IsNullOrEmpty(spouseId)) return null;
            var bedroomType = RoomTypeRepository.Instance?.SharedBedroomType;
            if (bedroomType == null) return null;
            foreach (Room room in detection.IterateRoomsOfType(bedroomType))
            {
                if (room == null || room.HasDisposed || !room.HasRoofs || room.OwnershipByWorker.Count != 2 ||
                    !room.OwnershipByWorker.ContainsKey(worker)) continue;
                foreach (HumanoidInstance owner in room.OwnershipByWorker.Keys)
                    if (GetStableWorkerId(owner) == spouseId && IsExclusiveCoupleBedroom(room, worker, owner)) return room;
            }
            return null;
        }

        private static bool IsExclusiveCoupleBedroom(Room room, HumanoidInstance worker, HumanoidInstance spouse)
        {
            var regularBeds = AccessTools.Field(typeof(Room), "regularBeds")?.GetValue(room) as IEnumerable;
            var guestBeds = AccessTools.Field(typeof(Room), "guestBeds")?.GetValue(room) as IEnumerable;
            if (regularBeds == null || guestBeds == null) return false;
            foreach (object guestBed in guestBeds) if (guestBed != null) return false;
            bool firstBed = false, secondBed = false;
            int count = 0;
            foreach (object item in regularBeds)
            {
                var bed = item as BedComponentInstance;
                if (bed == null) return false;
                count++;
                var owner = bed.OwnerBuilding?.BuildingOwnershipInfo?.Owner;
                if (ReferenceEquals(owner, worker)) firstBed = true;
                else if (ReferenceEquals(owner, spouse)) secondBed = true;
                else return false;
            }
            return count == 2 && firstBed && secondBed;
        }

        internal void RecordCoupleSleepOverlap(StatsInstance stats)
        {
            if (!GameplayEnabled || stats == null) return;
            var worker = stats.OwnerHumanoidInstance;
            if (!TryGetCoupleBedroom(worker, out HumanoidInstance spouse, out Room room) ||
                !spouse.IsSleeping || !ReferenceEquals(spouse.Room, room)) return;
            if (!TryLoadState(out SaveState state, out _, out _)) return;
            long now = WorldDate.Current.MinutesTotal;
            string workerId = GetStableWorkerId(worker);
            string spouseId = GetStableWorkerId(spouse);
            state.SleepOverlaps.RemoveAll(item => item.WorkerId == workerId || item.WorkerId == spouseId);
            state.SleepOverlaps.Add(new SleepOverlap { WorkerId = workerId, SpouseId = spouseId, RoomCenter = room.Center.ToString(), TimeMinutes = now });
            state.SleepOverlaps.Add(new SleepOverlap { WorkerId = spouseId, SpouseId = workerId, RoomCenter = room.Center.ToString(), TimeMinutes = now });
        }

        internal void ApplyCoupleBedroomSleep(BaseSleepGoalHumanoid goal, HumanoidInstance worker)
        {
            if (!TryGetCoupleBedroom(worker, out HumanoidInstance spouse, out Room room)) return;
            var date = WorldDate.Current;
            var workerBase = WorkerBaseRepository.Instance?.BaseWorker;
            if (date == null || workerBase == null || goal.TotalTickingTime < workerBase.MinSleepEffectorTime * date.MinutesInHour) return;
            var sleepTarget = goal.GetTarget(TargetIndex.A);
            var sleptBed = sleepTarget.GetObjectAs<BedComponentInstance>();
            if (!sleepTarget.IsInitialized || sleptBed?.OwnerBuilding?.BuildingOwnershipInfo?.Owner != worker) return;
            var repository = RoomTypeRepository.Instance;
            if (repository == null || !ReferenceEquals(room.RoomType, repository.SharedBedroomType)) return;
            var sharedEffects = room.RoomType.GetSleepEffectors(room.Impressiveness);
            var privateEffects = repository.SingleBedroomType?.GetSleepEffectors(room.Impressiveness);
            if (sharedEffects == null || privateEffects == null) return;
            foreach (string effect in sharedEffects) EndWorkerEffect(worker, effect);
            foreach (string effect in privateEffects) StartWorkerEffect(worker, effect);

            // The game applies sleep effects before firing WakeUp, so record overlap here.
            RecordCoupleSleepOverlap(worker.Stats);
            if (!TryLoadState(out SaveState state, out _, out _)) return;
            string workerId = GetStableWorkerId(worker), spouseId = GetStableWorkerId(spouse);
            long now = date.MinutesTotal;
            SleepOverlap overlap = state.SleepOverlaps.Find(item => item.WorkerId == workerId && item.SpouseId == spouseId &&
                item.RoomCenter == room.Center.ToString() && now >= item.TimeMinutes && now - item.TimeMinutes <= date.MinutesInDay);
            state.SleepOverlaps.RemoveAll(item => item.WorkerId == workerId);
            if (overlap == null) return;
            float affection = GetAffectionTowards(worker, spouse);
            if (affection == Single.MinValue || Single.IsNaN(affection)) return;
            string effectId = affection >= 80f ? "VG_CoupleSleepJoy" : affection >= 40f ? "VG_CoupleSleepWarmth" :
                affection < 0f ? "VG_CoupleSleepUnease" : null;
            if (effectId == null) return;
            if (!RuntimeEffectRegistry.EnsureRegistered()) return;
            StartWorkerEffect(worker, effectId);
        }
    }

    [HarmonyPatch(typeof(BaseSleepGoalHumanoid), "HandleHumanoidEffectors")]
    internal static class CoupleBedroomEffectPatch
    {
        private static void Postfix(BaseSleepGoalHumanoid __instance, HumanoidInstance __0)
        {
            try { Plugin.Instance?.ApplyCoupleBedroomSleep(__instance, __0); }
            catch (Exception ex) { Plugin.Instance?.LogPatchError("Couple bedroom effect failed: " + ex); }
        }
    }

    [HarmonyPatch]
    internal static class CoupleRoleBedroomPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method("NSMedieval.Roles.Role:HasOwnRoomAndFurnitureRequirements");
            yield return AccessTools.Method("NSMedieval.UI.Utils.HumanoidRoleUtils:GetMissingRequirements");
            yield return AccessTools.Method("NSMedieval.UI.Utils.HumanoidRoleUtils:FillNextLevelLines");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(RoomDetection), nameof(RoomDetection.GetSingleOwnerRoom));
            var replacement = AccessTools.Method(typeof(CoupleRoleBedroomPatch), nameof(GetRoleBedroom));
            return instructions.MethodReplacer(original, replacement);
        }

        private static Room GetRoleBedroom(RoomDetection detection, HumanoidInstance worker, RoomType roomType)
        {
            Room original = detection.GetSingleOwnerRoom(worker, roomType);
            if (original != null || roomType != null) return original;
            try { return Plugin.Instance?.FindCoupleRoleBedroom(detection, worker); }
            catch (Exception ex) { Plugin.Instance?.LogPatchError("Couple role bedroom lookup failed: " + ex); return null; }
        }
    }

}

