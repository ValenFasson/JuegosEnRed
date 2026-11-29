using Photon.Pun;
using Shooter.Flow;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace Shooter.Rounds
{
    public static class RoundCombatContext
    {
        internal const string OwnerReadyKey = "sh.ownerCombatReady";

        public static int MatchIndex => ShooterSceneFlow.Active != null ? ShooterSceneFlow.Active.MatchIndex : 0;
        public static int Number => RoundManager.Active != null ? RoundManager.Active.RoundNumber : 0;
        public static bool Enabled => RoundManager.Active != null && RoundManager.Active.UsesCombatHealth;
        public static RoundPhase Phase => RoundManager.Active != null ? RoundManager.Active.Phase : RoundPhase.Waiting;

        public static bool CanLocalPlay => RoundManager.Active == null || (Enabled && RoundManager.Active.CanLocalPlay);

        public static bool CanPlay(int actor)
        {
            return RoundManager.Active == null || (Enabled && RoundManager.Active.CanActorPlay(actor));
        }

        public static bool Accepts(int match, int round, int actor)
        {
            return IsCurrentRound(match, round) && CanPlay(actor);
        }

        // INTEGRATION: call from PlayerHealth on the Master Client.
        public static bool ReportElimination(int actor, int match, int round)
        {
            if (!PhotonNetwork.IsMasterClient || !IsCurrentRound(match, round) || Phase != RoundPhase.Playing)
            {
                return false;
            }

            if (IsEliminated(actor, match, round))
            {
                return true;
            }

            if (!CanPlay(actor))
            {
                return false;
            }

            return WriteAsMaster(GetDeadKey(actor), match, round);
        }

        public static bool IsEliminated(int actor, int match, int round)
        {
            if (!PhotonNetwork.InRoom)
            {
                return false;
            }

            return HasToken(PhotonNetwork.CurrentRoom.CustomProperties, GetDeadKey(actor), match, round);
        }

        // INTEGRATION: call after resetting authoritative combat state.
        public static bool ConfirmMasterReset(int actor, int match, int round)
        {
            if (!PhotonNetwork.IsMasterClient || !IsCurrentRound(match, round) || !RoundManager.Active.CanActorPrepare(actor, round))
            {
                return false;
            }

            if (HasToken(PhotonNetwork.CurrentRoom.CustomProperties, GetResetKey(actor), match, round))
            {
                return true;
            }

            return WriteAsMaster(GetResetKey(actor), match, round);
        }

        // INTEGRATION: call after applying the local combat reset.
        public static bool ConfirmLocalReset(int match, int round)
        {
            if (!IsCurrentRound(match, round))
            {
                return false;
            }

            int actor = PhotonNetwork.LocalPlayer.ActorNumber;

            if (!RoundManager.Active.CanActorPrepare(actor, round))
            {
                return false;
            }

            if (HasToken(PhotonNetwork.LocalPlayer.CustomProperties, OwnerReadyKey, match, round))
            {
                return true;
            }

            Hashtable properties = new Hashtable
            {
                { OwnerReadyKey, new[] { match, round } }
            };

            return PhotonNetwork.LocalPlayer.SetCustomProperties(properties);
        }

        public static bool IsResetConfirmed(int actor, int match, int round)
        {
            if (!PhotonNetwork.InRoom)
            {
                return false;
            }

            Hashtable roomProperties = PhotonNetwork.CurrentRoom.CustomProperties;
            Hashtable playerProperties = PhotonNetwork.CurrentRoom.GetPlayer(actor)?.CustomProperties;

            return HasToken(roomProperties, GetResetKey(actor), match, round) && HasToken(playerProperties, OwnerReadyKey, match, round);
        }

        private static bool IsCurrentRound(int match, int round)
        {
            if (!Enabled || !PhotonNetwork.InRoom || round <= 0 || match != MatchIndex || round != Number)
            {
                return false;
            }

            return ShooterSceneFlow.Active == null || ShooterSceneFlow.Active.CanRunRounds;
        }

        private static bool WriteAsMaster(string key, int match, int round)
        {
            if (!PhotonNetwork.IsMasterClient || !IsCurrentRound(match, round))
            {
                return false;
            }

            if (!PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoundManager.RevisionKey, out object revision))
            {
                return false;
            }

            Hashtable expected = new Hashtable
            {
                { RoundManager.RevisionKey, revision }
            };

            if (!ShooterSceneFlow.GuardRoundWrite(expected))
            {
                return false;
            }

            Hashtable properties = new Hashtable
            {
                { key, new[] { match, round } }
            };

            return PhotonNetwork.CurrentRoom.SetCustomProperties(properties, expected);
        }

        private static bool HasToken(Hashtable properties, string key, int match, int round)
        {
            if (properties == null || !properties.TryGetValue(key, out object value) || value is not int[] token || token.Length != 2)
            {
                return false;
            }

            return token[0] == match && token[1] == round;
        }

        private static string GetDeadKey(int actor)
        {
            return $"sh.eliminated.{actor}";
        }

        private static string GetResetKey(int actor)
        {
            return $"sh.combatReady.{actor}";
        }
    }
}