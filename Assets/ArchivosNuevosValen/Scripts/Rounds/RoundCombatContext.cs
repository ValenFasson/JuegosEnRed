using Photon.Pun;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace Shooter.Rounds
{
    // INTEGRATION: the owner of PlayerHealth must provide this interface (directly or via its combat coordinator).
    // The current PlayerHealth already exposes CurrentHealth, but does not declare
    // this contract or reset its state for each round. Do NOT add a second health component.
    public interface IRoundCombatHealth
    {
        float CurrentHealth { get; }
        // INTEGRATION: set this to the round number only after the owner has
        // applied health AND its weapon/reset state. Initialize to -1. A separate
        // combat-owned coordinator may implement this interface instead of PlayerHealth.
        int PreparedRound { get; }
    }

    // Opt-in boundary for the team's combat systems. No compile-time references to
    // PlayerHealth, GunCombatAuthority, PlayerWeaponController or LiveOps classes.
    public static class RoundCombatContext
    {
        public static bool Enabled => RoundManager.Active != null && RoundManager.Active.UsesCombatHealth;
        public static int Number => Enabled ? RoundManager.Active.RoundNumber : 0;
        public static RoundPhase Phase => Enabled ? RoundManager.Active.Phase : RoundPhase.Waiting;

        public static bool CanPlay(int actor) => !Enabled || RoundManager.Active.CanActorPlay(actor);
        public static bool CanLocalPlay => !Enabled || (PhotonNetwork.InRoom && RoundManager.Active.CanLocalPlay);
        public static bool Accepts(int round, int actor) => round == Number && CanPlay(actor);
        public static string HealthKey(int actor) => RoundManager.HealthKey(actor, Number);
        public static string HealthKey(int actor, int round) => RoundManager.HealthKey(actor, round);

        // INTEGRATION: during Countdown, combat's Master-side coordinator must
        // reset authoritative health, starting weapon, magazine/reserve and pending reloads
        // for this actor, then call this method. Repeat on Master migration only for
        // unconfirmed actors. Owner-side controllers must apply the reset before combat.
        // A true return means queued, NOT server-confirmed. The round manager waits
        // for the properties and the player's independent spawn acknowledgement.
        public static bool ConfirmReset(int actor, int round, float resetHealth)
        {
            if (!Enabled || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient ||
                !RoundManager.Active.CanActorPrepare(actor, round) || !IsValidHealth(resetHealth) || resetHealth <= 0f)
                return false;
            if (RoundManager.Active.HasCombatReset(actor)) return true;
            return PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
            {
                { HealthKey(actor, round), resetHealth },
                { RoundManager.CombatReadyKey(actor, round), true }
            });
        }

        public static bool IsResetConfirmed(int actor, int round) => Enabled && PhotonNetwork.InRoom &&
            Phase == RoundPhase.Countdown && round == Number && RoundManager.Active.HasCombatReset(actor);

        // INTEGRATION: PlayerHealth must publish its authoritative resulting value here,
        // and mirror this round's property on clients. The caller must retain its own
        // authoritative health accumulator, reject healing dead players and stale RPCs.
        // GunCombatAuthority must validate sender, phase, round token and target before
        // applying damage; ammo/reload RPCs and persisted keys also need the round token.
        // This method transports a confirmed-by-authority value; it never calculates damage.
        public static bool PublishHealth(int actor, int round, float health)
        {
            if (!Enabled || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient ||
                !Accepts(round, actor) || !IsValidHealth(health)) return false;
            return PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { HealthKey(actor, round), health } });
        }

        private static bool IsValidHealth(float value) => value >= 0f &&
            !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
