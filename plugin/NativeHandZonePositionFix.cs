using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// Assigns a deterministic DestinationPosition on ZoneHand ZoneChanges when the server packet omits one,
// preferring explicit ZONE_POSITION changes in the same batch or upcoming tasks and otherwise appending
// to the rightmost hand slot so generated cards do not flash on the far left before sliding right.
internal static class NativeHandZonePositionFix
{
    internal static void Initialize(Harmony harmony)
    {
        MethodInfo target = AccessTools.Method(typeof(ZoneMgr), "AddServerZoneChanges", new[]
        {
            typeof(PowerTaskList),
            typeof(int),
            typeof(int),
            typeof(ZoneMgr.ChangeCompleteCallback),
            typeof(object)
        });
        if (target != null)
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(NativeHandZonePositionFix), nameof(AfterAddServerZoneChanges)));
    }

    private static void AfterAddServerZoneChanges(PowerTaskList __0, int __1, int __2, ref ZoneChangeList __result)
    {
        if (__result == null) return;
        try
        {
            List<ZoneChange> changes = __result.GetChanges();
            if (changes == null || changes.Count == 0) return;

            Dictionary<int, int> upcomingZonePosByEntity = null;
            if (__0 != null)
            {
                List<PowerTask> tasks = __0.GetTaskList();
                if (tasks != null && tasks.Count > 0)
                {
                    int startIdx = Math.Max(0, __1);
                    for (int i = startIdx; i < tasks.Count; i++)
                    {
                        PowerTask task = tasks[i];
                        if (task == null) continue;
                        if (task.GetPower() is Network.HistTagChange tc && tc.Tag == (int)GAME_TAG.ZONE_POSITION && tc.Value > 0)
                        {
                            if (upcomingZonePosByEntity == null) upcomingZonePosByEntity = new Dictionary<int, int>();
                            if (!upcomingZonePosByEntity.ContainsKey(tc.Entity))
                                upcomingZonePosByEntity[tc.Entity] = tc.Value;
                        }
                    }
                }
            }

            var nextAppendPosByHand = new Dictionary<ZoneHand, int>();

            for (int i = 0; i < changes.Count; i++)
            {
                ZoneChange change = changes[i];
                if (change == null) continue;

                ZoneHand dstHand = change.GetDestinationZone() as ZoneHand;
                if (dstHand == null) continue;

                if (change.HasDestinationPosition() && change.GetDestinationPosition() > 0)
                {
                    int explicitPos = change.GetDestinationPosition();
                    if (nextAppendPosByHand.TryGetValue(dstHand, out int curNext) && explicitPos >= curNext)
                        nextAppendPosByHand[dstHand] = explicitPos + 1;
                    continue;
                }

                if (!nextAppendPosByHand.TryGetValue(dstHand, out int nextPos))
                {
                    int maxPos = dstHand.GetCardCount();
                    List<Card> existingCards = dstHand.GetCards();
                    if (existingCards != null)
                    {
                        for (int cIdx = 0; cIdx < existingCards.Count; cIdx++)
                        {
                            Card existingCard = existingCards[cIdx];
                            if (existingCard == null) continue;
                            int zp = existingCard.GetZonePosition();
                            if (zp > maxPos) maxPos = zp;
                            Entity existingEnt = existingCard.GetEntity();
                            if (existingEnt != null)
                            {
                                int ezp = existingEnt.GetZonePosition();
                                if (ezp > maxPos) maxPos = ezp;
                            }
                        }
                    }
                    nextPos = maxPos + 1;
                    nextAppendPosByHand[dstHand] = nextPos;
                }

                Entity entity = change.GetEntity();
                int entId = entity != null ? entity.GetEntityId() : 0;
                int targetPos = 0;

                if (entId > 0)
                {
                    for (int j = i + 1; j < changes.Count; j++)
                    {
                        ZoneChange later = changes[j];
                        if (later == null) continue;
                        Entity laterEnt = later.GetEntity();
                        if (laterEnt != null && laterEnt.GetEntityId() == entId
                            && later.HasDestinationPosition() && later.GetDestinationPosition() > 0)
                        {
                            targetPos = later.GetDestinationPosition();
                            break;
                        }
                    }

                    if (targetPos <= 0 && upcomingZonePosByEntity != null)
                        upcomingZonePosByEntity.TryGetValue(entId, out targetPos);
                }

                if (targetPos <= 0 && entity != null)
                {
                    int entZp = entity.GetZonePosition();
                    if (entZp > 0) targetPos = entZp;
                }

                if (targetPos <= 0)
                {
                    targetPos = nextPos;
                    nextAppendPosByHand[dstHand] = nextPos + 1;
                }
                else if (targetPos >= nextPos)
                {
                    nextAppendPosByHand[dstHand] = targetPos + 1;
                }

                change.SetDestinationPosition(targetPos);
            }
        }
        catch
        {
        }
    }
}
