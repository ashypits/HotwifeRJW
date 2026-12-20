using System.Linq;
using HarmonyLib;
using HotwifeRJW.Relationships;
using RimWorld;
using ShameAndDesire;
using Verse;
using static HotwifeRJW.Relationships.RelationshipLogic;

namespace HotwifeRJW.InfidelityLink;

// Never turn a Bull privilege into a reciprocal S&D deal. Keep pre-existing external data intact.
[HarmonyPatch(typeof(Deals), nameof(Deals.Has))]
internal static class ReadDeal
{
    static void Postfix(Pawn giver, Pawn receiver, ref bool __result)
    {
        if (__result && Adapter.WrongDirection(giver, receiver)) __result = false;
    }
}
[HarmonyPatch(typeof(DealRules), nameof(DealRules.CanGive))]
internal static class OfferRule
{
    static bool Prefix(Pawn giver, Pawn receiver) => !Adapter.WrongDirection(giver, receiver);
}
[HarmonyPatch(typeof(Deals), nameof(Deals.Give))]
internal static class CreateDeal
{
    static bool Prefix(Pawn giver, Pawn receiver) => !Adapter.WrongDirection(giver, receiver);
    static void Postfix(Pawn giver, Pawn receiver)
    {
        if (Integration.Active && giver != null && receiver != null) State?.QueueSync(giver, receiver);
    }
}
[HarmonyPatch(typeof(Deals), nameof(Deals.End))]
internal static class EndDeal
{
    static void Postfix(Pawn giver, Pawn receiver)
    {
        if (Integration.Active && giver != null && receiver != null) State?.QueueSync(giver, receiver);
    }
}
[HarmonyPatch(typeof(InteractionWorker_DealTalk), nameof(InteractionWorker_DealTalk.RandomSelectionWeight))]
internal static class DealWeight
{
    static void Postfix(Pawn initiator, Pawn recipient, InteractionDef ___interaction, ref float __result)
    {
        if (__result <= 0) return;
        bool urge = ___interaction == InfidelityDefOf.SD_UrgeDeal;
        if (Adapter.WrongDirection(urge ? initiator : recipient, urge ? recipient : initiator)) __result = 0;
    }
}
[HarmonyPatch(typeof(Action_AskDeal), nameof(Action_AskDeal.TryGiveJob))]
internal static class AskAction
{
    static bool Prefix(Pawn pawn) => !Integration.Active || !IsAdult(pawn) || !pawn.IsColonist ||
        (pawn.gender == Gender.Female && Partners(pawn).Any(p => !Adapter.WrongDirection(p, pawn)));
}
[HarmonyPatch(typeof(Action_UrgeDeal), nameof(Action_UrgeDeal.TryGiveJob))]
internal static class OfferAction
{
    static bool Prefix(Pawn pawn) => !Integration.Active || !IsAdult(pawn) || !pawn.IsColonist ||
        (pawn.gender == Gender.Male && !RelationshipTraits.IsBull(pawn));
}
// Do not treat an ideology or a global RJW setting as reciprocal permission for colony couples.
[HarmonyPatch(typeof(Infidelity), nameof(Infidelity.IsOpen))]
internal static class NoOpenRelationship
{
    static void Postfix(Pawn pawn, ref bool __result)
    {
        if (__result && Integration.Active && IsAdult(pawn) && Partners(pawn).Any(p => Adapter.Restricted(pawn, p)))
            __result = false;
    }
}
[HarmonyPatch(typeof(Infidelity), nameof(Infidelity.Check))]
internal static class BullPartner
{
    static void Postfix(Pawn actor, Pawn lover, bool rape, bool actorIsVictim, ref InfidelityKind __result)
    {
        if (__result != InfidelityKind.None && !rape && !actorIsVictim && Integration.Active && Agreements.BullException(lover, actor))
            __result = InfidelityKind.None;
    }
}
[HarmonyPatch(typeof(Infidelity), nameof(Infidelity.MayFoolAround))]
internal static class BullFreedom
{
    static void Postfix(Pawn pawn, ref bool __result)
    {
        if (Integration.Active && RelationshipTraits.IsBull(pawn)) __result = true;
    }
}

// Use the existing response row without permanently granting or changing any S&D identity.
[HarmonyPatch(typeof(InfidelityReactionDef), nameof(InfidelityReactionDef.Row))]
internal static class QuirkRow
{
    static void Postfix(InfidelityReactionDef __instance, InfidelityRole role, InfidelityKind kind, SDPawnData data, ref InfidelityRow __result)
    {
        if (!Integration.Active || role != InfidelityRole.Lover || kind != InfidelityKind.Shared ||
            !IsAdult(data?.pawn) || !RelationshipTraits.HasQuirk(data.pawn, "Cuckold")) return;
        var row = __instance.rows.FirstOrDefault(r => r.role == role && r.identity == InfidelityDefOf.SD_Identity_Cuckold && r.kinds.Contains(kind));
        if (row != null) __result = row;
    }
}

[HarmonyPatch(typeof(InteractionWorker_Confess), nameof(InteractionWorker_Confess.Interacted))]
internal static class HeardConfession
{
    static void Postfix(Pawn initiator, Pawn recipient)
    {
        if (!Integration.Active) return;
        int id = SDTalks.EncounterOf(initiator);
        if (id != 0 && Knowing.WasTold(recipient, id))
            State?.HeardExternal(initiator, recipient, SDTalks.AboutOf(initiator), id, true);
    }
}
[HarmonyPatch(typeof(InteractionWorker_Gossip), nameof(InteractionWorker_Gossip.Interacted))]
internal static class HeardGossip
{
    static void Postfix(Pawn initiator, Pawn recipient)
    {
        if (!Integration.Active) return;
        int id = SDTalks.EncounterOf(initiator);
        if (id != 0 && Knowing.WasTold(recipient, id))
            State?.HeardExternal(SDTalks.AboutOf(initiator), recipient, null, id, false);
    }
}
[HarmonyPatch(typeof(InteractionWorker_TellAbout), nameof(InteractionWorker_TellAbout.Interacted))]
internal static class HeardShared
{
    static void Postfix(Pawn initiator, Pawn recipient)
    {
        if (Integration.Active && IsCouple(initiator, recipient))
            State?.HeardExternal(initiator, recipient, SDTalks.AboutOf(initiator), SDTalks.EncounterOf(initiator), true);
    }
}
