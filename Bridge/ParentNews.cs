using System;
using System.Linq;
using HotwifeRJW.Relationships;
using ShameAndDesire;
using Verse;
using static HotwifeRJW.Relationships.RelationshipLogic;

namespace HotwifeRJW.InfidelityLink;

internal sealed partial class Adapter
{
    // Do not write to S&D's knownOffspring. A later hourly pass should see the
    // locally confirmed receipt, including when S&D was enabled after the birth.
    private static void AlreadyReacted(SDPawnData __0, string __1, ref bool __result)
    {
        if (__result || !Integration.Active || __0?.pawn == null) return;
        __result = State?.HasDiscovery(PregnancyDiscovery.Receipt(__1, __0.pawn)) == true;
    }

    private static bool HasNativeMood(Pawn p, Pawn mother, bool born) =>
        p.needs.mood.thoughts.memories.Memories.Any(m => m.otherPawn == mother &&
            (born ? m.def.defName == "SD_ChildByAnother" :
                m.def.defName is "SD_PregnantByAnother" or "SD_BredByAnother"));

    public ParentNewsResult ParentNews(Pawn partner, Pawn mother, Pawn father, string eventId, bool born)
    {
        try
        {
            var data = SDGameComponent.Find(partner);
            if (data != null && Ready(partner))
            {
                var known = data.OfInfidelity().knownOffspring;
                if (!known.Contains(eventId) && Ready(mother))
                    InfidelityCompare.LoversSee(mother);
                if (HasNativeMood(partner, mother, born)) return ParentNewsResult.Native;
            }

            // Preserve explicit exemptions. Merely having a profile is not an exemption.
            if (!born && ThemeLinks.IsHaremHead(partner)) return ParentNewsResult.Excluded;
            bool forced = BodyFluids.Forced(mother, father, out bool victim);
            if (victim) return ParentNewsResult.Excluded;
            var kind = Infidelity.Check(mother, father, partner, InfidelityView.Lover, rape: forced, actorIsVictim: victim);
            if (kind == InfidelityKind.None) return ParentNewsResult.Excluded;
            return kind == InfidelityKind.Shared ? ParentNewsResult.Shared : ParentNewsResult.Local;
        }
        catch (Exception ex)
        {
            Log.WarningOnce("[HotwifeRJW] Infidelity parent news unavailable. Using local reactions. " + ex, 211034);
            return HasNativeMood(partner, mother, born) ? ParentNewsResult.Native : ParentNewsResult.Local;
        }
    }
}
