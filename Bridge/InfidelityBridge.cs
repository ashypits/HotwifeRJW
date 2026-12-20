using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HotwifeRJW.Relationships;
using RimWorld;
using ShameAndDesire;
using Verse;
using static HotwifeRJW.Relationships.RelationshipLogic;

namespace HotwifeRJW.InfidelityLink;

[StaticConstructorOnStartup]
internal sealed partial class Adapter : IInfidelity
{
    internal const string HarmonyId = "betaforher.hotwiferjw.infidelity";
    static Adapter()
    {
        try
        {
            var harmony = new Harmony(HarmonyId);
            harmony.PatchAll(typeof(Adapter).Assembly);
            Integration.Bridge = new Adapter();
            SignalBus.Received += Signal;
            SDGameComponent.PawnAdmitted += Admitted;
            SDTab.PersonLines.Add(PersonLines);
            ThemeLinks.PursuitWeights.Add(Weight);
            Optional(harmony, typeof(InfidelityCompare), "Knows", nameof(AlreadyReacted), new[] { typeof(SDPawnData), typeof(string) });
            Optional(harmony, typeof(SeducerKeeps), "MayAsk", nameof(GuardBond), new[] { typeof(Pawn), typeof(Pawn) });
            Optional(harmony, typeof(DealRules), "MayOfferBack", nameof(OneWay), new[] { typeof(SDPawnData), typeof(Pawn) });
            Optional(harmony, typeof(InfidelityJealousy), "Jealous", nameof(GuardJealousy), new[] { typeof(Pawn), typeof(Pawn), typeof(bool).MakeByRefType() });
            Log.Message("[HotwifeRJW] Infidelity support registered.");
        }
        catch (Exception e)
        {
            Integration.Bridge = null;
            new Harmony(HarmonyId).UnpatchAll(HarmonyId);
            Log.Warning("[HotwifeRJW] Unable to initialize Infidelity support. Using standalone rules. " + e);
        }
    }

    private static void Optional(Harmony harmony, Type owner, string name, string function, Type[] signature)
    {
        try
        {
            var method = AccessTools.DeclaredMethod(owner, name, signature);
            if (method == null || method.ReturnType != typeof(bool)) throw new MissingMethodException(name);
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(Adapter), function));
        }
        catch (Exception ex) { Log.Warning("[HotwifeRJW] Optional compatibility check skipped: " + name + " " + ex.Message); }
    }

    static void GuardBond(Pawn __0, Pawn __1, ref bool __result)
    {
        if (__result && Integration.Active && MistressBullRelations.HasRole(__0, __1)) __result = false;
    }
    static void GuardJealousy(Pawn __0, Pawn __1, ref bool __result)
    {
        if (__result && Integration.Active && Agreements.BullException(__0, __1)) __result = false;
    }
    static void OneWay(SDPawnData __0, Pawn __1, ref bool __result)
    {
        if (__result && Restricted(__0?.pawn, __1)) __result = false;
    }

    internal static bool Restricted(Pawn a, Pawn b) => Integration.Active && IsCouple(a, b) &&
        (a.IsColonist || b.IsColonist || a.IsSlaveOfColony || b.IsSlaveOfColony);
    internal static bool WrongDirection(Pawn giver, Pawn receiver) => Restricted(giver, receiver) &&
        (giver.gender != Gender.Male || receiver.gender != Gender.Female || RelationshipTraits.IsBull(giver));
    public bool Active => InfidelityDefOf.SD_Infidelity?.IsActive == true;
    public bool Ready(Pawn p) => SDGate.Allowed(p) && SDGameComponent.Find(p) != null;
    public bool HasIdentity(Pawn p, bool hw) => SDGate.Allowed(p) && SDIdentity.Has(p, hw ? InfidelityDefOf.SD_Identity_Hotwife : InfidelityDefOf.SD_Identity_Cuckold);
    public bool HasDeal(Pawn giver, Pawn receiver) => ThemeLinks.HasDeal(giver, receiver);
    public bool Owns(Pawn evaluator, Pawn a, Pawn b) => SDTopics.Owns(SexTopic.PhysicalLove, evaluator, a, b);
    public bool HandlesWitnesses => !SDTopics.OtherWins(SexTopic.PhysicalLove);
    public bool IsNeutral(Pawn actor, Pawn other, Pawn lover)
    {
        var kind = Infidelity.ToLover(actor, other, lover, false, false);
        return kind == InfidelityKind.None || kind == InfidelityKind.Paid || (kind == InfidelityKind.Shared && !HasDeal(lover, actor));
    }
    public float Trust(Pawn giver, Pawn receiver, out bool settled)
    {
        var value = Deals.TrustOf(giver, receiver);
        settled = value?.settled == true;
        return value?.trust ?? 30f;
    }
    public bool Paid(Pawn a, Pawn b) => RjwSexSource.Paid(a, b);
    public bool MaySeek(Pawn p) => RelationshipTraits.IsBull(p) || (!ThemeLinks.KeepsToOne(p) && ThemeLinks.MayFoolAround(p));

    public int NextOffer(Pawn a, Pawn b)
    {
        if (!Ready(a) || !Ready(b)) return -1;
        return Math.Max(SDGameComponent.Find(a).OfInfidelity().nextDealTalkTick, SDGameComponent.Find(b).OfInfidelity().nextDealTalkTick);
    }
    public bool Ask(Pawn a, Pawn b)
    {
        if (!Agreements.Pair(a, b, out var man, out var woman) || !Ready(man) || !Ready(woman) || HasDeal(man, woman)) return false;
        var data = SDGameComponent.Find(a);
        int now = Find.TickManager.TicksGame;
        if (now < data.OfInfidelity().nextDealTalkTick || now < SDGameComponent.Find(b).OfInfidelity().nextDealTalkTick)
        {
            Messages.Message("Infidelity needs more time before the next proposal.", MessageTypeDefOf.RejectInput, false);
            return false;
        }
        var def = a == woman ? InfidelityDefOf.SD_AskDeal : InfidelityDefOf.SD_UrgeDeal;
        if (data.pendingTalkDef == def && data.pendingTalkWith == b) return true;
        if (!SDTalks.MayGoTo(a, b)) return false;
        var talk = SDTalks.Queue(data, b, def, (Pawn)null);
        if (talk == null) return false;
        talk.walk = true;
        State?.MarkProposal(a, b);
        Messages.Message("Infidelity conversation queued for " + a.LabelShortCap + " and " + b.LabelShortCap + ".", MessageTypeDefOf.NeutralEvent, false);
        return true;
    }
    public bool Revoke(Pawn giver, Pawn receiver)
    {
        if (!Ready(giver) || !HasDeal(giver, receiver)) return false;
        Deals.End(giver, receiver);
        return !HasDeal(giver, receiver);
    }
    public bool Import(Pawn giver, Pawn receiver, float value, bool settled)
    {
        // This action is only offered for an existing, player-confirmed local agreement.
        if (!Ready(giver) || !Ready(receiver) || WrongDirection(giver, receiver) || HasDeal(giver, receiver) ||
            DealRules.RefusesToGive(SDGameComponent.Find(giver)) || DealRules.RefusesToTake(SDGameComponent.Find(receiver)))
        {
            Messages.Message("The current Infidelity profiles do not allow this transfer.", MessageTypeDefOf.RejectInput, false);
            return false;
        }
        Deals.Give(giver, receiver);
        var trust = Deals.TrustOf(giver, receiver);
        if (trust == null) return false;
        trust.trust = Math.Clamp(value, 1, 100); trust.settled = settled;
        State?.LogEvent(giver, receiver, "Transferred previous agreement to Infidelity", "Agreement");
        return true;
    }
    public bool Tell(Pawn a, Pawn b, Pawn other, int encounter, bool shared)
    {
        var data = SDGameComponent.Find(a);
        if (data == null || encounter == 0 || !Knowing.MayTell(a, encounter) || Knowing.Knows(b, encounter)) return false;
        return SDTalks.Queue(data, b, shared ? InfidelityDefOf.SD_TellAbout : InfidelityConfessDefOf.SD_Confess, other, encounter) != null;
    }
    private static void Admitted(SDPawnData data)
    {
        if (!Integration.Active || data?.pawn == null || State == null) return;
        foreach (var lover in Partners(data.pawn)) State.QueueSync(data.pawn, lover);
    }

    private static void Signal(SDSignal signal)
    {
        if (!Integration.Active || signal.nonConsensual || signal.isWhoring || signal.actorIsVictim || State == null) return;
        if (signal.def == InfidelityCloseDefOf.SD_DealAgreed)
        {
            State.QueueSync(signal.actor, signal.partner);
            return;
        }
        if (signal.def == SDDefOf.SD_SexFinished)
            RelationshipEvents.Link(signal.actor, signal.partner, signal.encounter);
        else if (signal.def == InfidelityDefOf.SD_SawPartnerStray && !signal.actorOnly && !signal.notCounted)
            RelationshipEvents.Seen(signal.actor, signal.partner, signal.witness, signal.actorAware, true, signal.encounter);
    }

    private static float Weight(Pawn pawn, Pawn target)
    {
        if (!Integration.Active || !IsAdult(pawn) || !IsAdult(target) || State == null) return 1f;
        var woman = pawn.gender == Gender.Female ? pawn : target;
        var bull = woman == pawn ? target : pawn;
        if (woman.gender != Gender.Female || !RelationshipTraits.IsBull(bull)) return 1f;
        return 1 + State.Interest(woman, bull) * .5f + (MistressBullRelations.HasRole(woman, bull) ? .5f : 0);
    }
    private static IEnumerable<string> PersonLines(Pawn from, Pawn about)
    {
        if (!Integration.Active || !IsAdult(from) || !IsAdult(about) || State == null) yield break;
        if (MistressBullRelations.HasRole(from, about)) yield return "HotwifeRJW · Mistress / Bull";
        var interest = State.InterestFor(from, about);
        if (interest != null) yield return "Bull interest  " + interest.Value.ToString("P0") + " · " + Rules.InterestStage(interest.Value);
        if (Agreements.BullException(from, about)) yield return "Bull · no jealousy";
    }
}
