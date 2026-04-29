using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MoodChainReaction
{
    [DefOf]
    public static class MCRDefOf
    {
        public static ThoughtDef MCR_MyFriendIsHappy;
        public static ThoughtDef MCR_MyGoodFriendIsHappy;
        public static ThoughtDef MCR_ADislikableGuyIsHappy;
        public static ThoughtDef MCR_MyEnemyIsHappy;

        public static ThoughtDef MCR_MyFriendIsSad;
        public static ThoughtDef MCR_MyGoodFriendIsSad;
        public static ThoughtDef MCR_ADislikableGuyIsSad;
        public static ThoughtDef MCR_MyEnemyIsSad;

        public static ThoughtDef MCR_CannotHelpLaughing;
        public static ThoughtDef MCR_LaughedSoHard;

        public static HediffDef MCR_BellyLaughingHediff;
        public static HediffDef MCR_TiredFromLaughing;

        public static AbilityDef MCR_BellyLaugh;

        public static MentalStateDef MCR_BellyLaughing;

        static MCRDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MCRDefOf));
        }
    }

    public enum MCRMoodBand
    {
        Neutral,
        Sad,
        Happy
    }

    public class GameComponent_MoodChainReaction : GameComponent
    {
        private Dictionary<int, MCRMoodBand> lastMoodBandByPawn = new Dictionary<int, MCRMoodBand>();

        private int nextMoodScanTick;
        private int nextJoyousAbilityScanTick;

        private const int MoodScanIntervalTicks = 60;
        private const int JoyousAbilityScanIntervalTicks = 600;

        public GameComponent_MoodChainReaction(Game game)
        {
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now >= nextMoodScanTick)
            {
                nextMoodScanTick = now + MoodScanIntervalTicks;
                RunMoodScan();
            }

            if (now >= nextJoyousAbilityScanTick)
            {
                nextJoyousAbilityScanTick = now + JoyousAbilityScanIntervalTicks;
                TryGrantJoyousAbility();
            }
        }

        private void RunMoodScan()
        {
            IReadOnlyList<Pawn> allPawns = PawnsFinder.AllMaps_Spawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn sourcePawn = allPawns[i];
                if (sourcePawn == null || sourcePawn.Dead || sourcePawn.needs?.mood == null || sourcePawn.mindState?.mentalBreaker == null)
                {
                    continue;
                }

                int pawnId = sourcePawn.thingIDNumber;
                MCRMoodBand current = GetMoodBand(sourcePawn);
                MCRMoodBand previous = lastMoodBandByPawn.TryGetValue(pawnId, out MCRMoodBand value) ? value : MCRMoodBand.Neutral;

                if (current != previous && current != MCRMoodBand.Neutral)
                {
                    NotifyObservers(sourcePawn, current, allPawns);
                }

                lastMoodBandByPawn[pawnId] = current;
            }
        }

        private static MCRMoodBand GetMoodBand(Pawn pawn)
        {
            if (pawn.mindState?.mentalBreaker == null || pawn.needs?.mood == null)
            {
                return MCRMoodBand.Neutral;
            }

            float mood = pawn.needs.mood.CurLevelPercentage;
            float minorThreshold = pawn.mindState.mentalBreaker.BreakThresholdMinor;
            if (mood <= minorThreshold)
            {
                return MCRMoodBand.Sad;
            }

            if (mood >= 1f - minorThreshold)
            {
                return MCRMoodBand.Happy;
            }

            return MCRMoodBand.Neutral;
        }

        private static void NotifyObservers(Pawn sourcePawn, MCRMoodBand sourceBand, IReadOnlyList<Pawn> allPawns)
        {
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn observer = allPawns[i];
                if (observer == null || observer == sourcePawn || observer.Dead)
                {
                    continue;
                }

                if (observer.needs?.mood == null)
                {
                    continue;
                }

                if (observer.story?.traits?.HasTrait(TraitDefOf.Psychopath) == true)
                {
                    continue;
                }

                int opinion = observer.relations?.OpinionOf(sourcePawn) ?? 0;
                ThoughtDef thoughtDef = PickThoughtForOpinion(opinion, sourceBand);
                if (thoughtDef != null)
                {
                    observer.needs.mood.thoughts.memories.TryGainMemory(thoughtDef, sourcePawn);
                }
            }
        }

        private static ThoughtDef PickThoughtForOpinion(int opinion, MCRMoodBand sourceBand)
        {
            bool friend = opinion >= 10 && opinion <= 50;
            bool goodFriend = opinion > 50;
            bool dislikable = opinion >= -50 && opinion <= -10;
            bool enemy = opinion < -50;

            if (sourceBand == MCRMoodBand.Happy)
            {
                if (goodFriend) return MCRDefOf.MCR_MyGoodFriendIsHappy;
                if (friend) return MCRDefOf.MCR_MyFriendIsHappy;
                if (enemy) return MCRDefOf.MCR_MyEnemyIsHappy;
                if (dislikable) return MCRDefOf.MCR_ADislikableGuyIsHappy;
            }
            else if (sourceBand == MCRMoodBand.Sad)
            {
                if (goodFriend) return MCRDefOf.MCR_MyGoodFriendIsSad;
                if (friend) return MCRDefOf.MCR_MyFriendIsSad;
                if (enemy) return MCRDefOf.MCR_MyEnemyIsSad;
                if (dislikable) return MCRDefOf.MCR_ADislikableGuyIsSad;
            }

            return null;
        }

        private static void TryGrantJoyousAbility()
        {
            TraitDef joyous = DefDatabase<TraitDef>.GetNamedSilentFail("Joyous");
            if (joyous == null)
            {
                return;
            }

            IReadOnlyList<Pawn> allPawns = PawnsFinder.AllMaps_Spawned;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn pawn = allPawns[i];
                if (pawn?.story?.traits == null || pawn.abilities == null)
                {
                    continue;
                }

                if (!pawn.story.traits.HasTrait(joyous))
                {
                    continue;
                }

                if (pawn.abilities.GetAbility(MCRDefOf.MCR_BellyLaugh) == null)
                {
                    pawn.abilities.GainAbility(MCRDefOf.MCR_BellyLaugh);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref lastMoodBandByPawn, "lastMoodBandByPawn", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref nextMoodScanTick, "nextMoodScanTick", 0);
            Scribe_Values.Look(ref nextJoyousAbilityScanTick, "nextJoyousAbilityScanTick", 0);
        }
    }

    public class CompProperties_AbilityBellyLaugh : CompProperties_AbilityEffect
    {
        public int durationTicks = 1200;

        public CompProperties_AbilityBellyLaugh()
        {
            compClass = typeof(CompAbilityEffect_BellyLaugh);
        }
    }

    public class CompAbilityEffect_BellyLaugh : CompAbilityEffect
    {
        public new CompProperties_AbilityBellyLaugh Props => (CompProperties_AbilityBellyLaugh)props;

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            BellyLaughUtility.StartBellyLaugh(parent.pawn, Props.durationTicks);
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return BellyLaughUtility.CanReceiveBellyLaugh(parent.pawn);
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            return BellyLaughUtility.CanReceiveBellyLaugh(parent.pawn);
        }
    }

    public static class BellyLaughUtility
    {
        private const float InfectRadius = 7f;

        public static bool CanReceiveBellyLaugh(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.health == null)
            {
                return false;
            }

            if (pawn.health.hediffSet.HasHediff(MCRDefOf.MCR_TiredFromLaughing))
            {
                return false;
            }

            return pawn.mindState?.mentalStateHandler != null;
        }

        public static void StartBellyLaugh(Pawn pawn, int durationTicks)
        {
            if (!CanReceiveBellyLaugh(pawn))
            {
                return;
            }

            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(MCRDefOf.MCR_BellyLaughingHediff);
            if (existing == null)
            {
                Hediff hediff = HediffMaker.MakeHediff(MCRDefOf.MCR_BellyLaughingHediff, pawn);
                HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                {
                    disappears.ticksToDisappear = durationTicks;
                }

                pawn.health.AddHediff(hediff);
            }
            else
            {
                HediffComp_Disappears disappears = existing.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                {
                    disappears.ticksToDisappear = Mathf.Max(disappears.ticksToDisappear, durationTicks);
                }
            }
        }

        public static void TryInfectNearby(Pawn sourcePawn)
        {
            if (sourcePawn?.MapHeld == null)
            {
                return;
            }

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(sourcePawn.PositionHeld, sourcePawn.MapHeld, InfectRadius, useCenter: true))
            {
                Pawn targetPawn = thing as Pawn;
                if (targetPawn == null || targetPawn == sourcePawn)
                {
                    continue;
                }

                if (!CanReceiveBellyLaugh(targetPawn))
                {
                    continue;
                }

                if (targetPawn.health.hediffSet.HasHediff(MCRDefOf.MCR_BellyLaughingHediff))
                {
                    continue;
                }

                StartBellyLaugh(targetPawn, 1200);
            }
        }

        public static void EnsureLaughMentalState(Pawn pawn)
        {
            if (pawn?.mindState?.mentalStateHandler == null)
            {
                return;
            }

            if (pawn.MentalStateDef != MCRDefOf.MCR_BellyLaughing)
            {
                pawn.jobs?.StopAll();
                pawn.mindState.mentalStateHandler.TryStartMentalState(
                    MCRDefOf.MCR_BellyLaughing,
                    "MCR_BellyLaughReason".Translate(),
                    forced: true,
                    forceWake: true,
                    causedByMood: false,
                    otherPawn: null,
                    transitionSilently: false,
                    causedByDamage: false,
                    causedByPsycast: false);
            }
        }

        public static void GiveStartThought(Pawn pawn)
        {
            if (pawn?.needs?.mood != null)
            {
                pawn.needs.mood.thoughts.memories.TryGainMemory(MCRDefOf.MCR_CannotHelpLaughing);
            }
        }

        public static void GiveEndEffects(Pawn pawn)
        {
            if (pawn == null || pawn.health == null)
            {
                return;
            }

            if (pawn.needs?.mood != null)
            {
                pawn.needs.mood.thoughts.memories.TryGainMemory(MCRDefOf.MCR_LaughedSoHard);
            }

            if (!pawn.health.hediffSet.HasHediff(MCRDefOf.MCR_TiredFromLaughing))
            {
                pawn.health.AddHediff(HediffMaker.MakeHediff(MCRDefOf.MCR_TiredFromLaughing, pawn));
            }

            if (pawn.MentalStateDef == MCRDefOf.MCR_BellyLaughing)
            {
                pawn.MentalState?.RecoverFromState();
            }
        }
    }

    public class Hediff_BellyLaughing : HediffWithComps
    {
        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            BellyLaughUtility.EnsureLaughMentalState(pawn);
            BellyLaughUtility.GiveStartThought(pawn);
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            BellyLaughUtility.EnsureLaughMentalState(pawn);

            if (Find.TickManager.TicksGame % 60 == 0)
            {
                BellyLaughUtility.TryInfectNearby(pawn);
            }
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            BellyLaughUtility.GiveEndEffects(pawn);
        }
    }

    public class MentalState_BellyLaugh : MentalState
    {
        public override RandomSocialMode SocialModeMax()
        {
            return RandomSocialMode.SuperActive;
        }

        public override void MentalStateTick(int delta)
        {
            base.MentalStateTick(delta);
            if (!pawn.health.hediffSet.HasHediff(MCRDefOf.MCR_BellyLaughingHediff))
            {
                RecoverFromState();
            }
        }
    }
}
