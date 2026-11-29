using System;
using System.Linq;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace Shooter.Rounds
{
    [DisallowMultipleComponent]
    public sealed class RoundManager : MonoBehaviourPunCallbacks
    {
        private const string RevisionKey = "sh.rev";
        private const string StateKey = "sh.state";
        private const string DeadRoundKey = "sh.deadRound";
        private const string ReadyKey = "sh.ready";
        private const string PreparedKey = "sh.prepared";
        private const string CombatModeKey = "sh.combat";
        [SerializeField] private bool useCombatHealth;
        public static RoundManager Active { get; private set; }
        public bool UsesCombatHealth => useCombatHealth;
        // INTEGRATION (combat/pickups): subscribe to RoundPreparing to reset the
        // new round, then read Phase/Number on late subscription or Master migration.
        // The owners of those systems must implement their own resets; this manager
        // never modifies their components or writes their ammunition/weapon state.
        public event Action<int> RoundPreparing;
        public event Action<int> RoundStarted;
        public event Action<int, int> RoundFinished;
        // INTEGRATION (LiveOps): consume only on the Master; deduplicate using the
        // match identity in the session. MapRotationService.GetMap(matchIndex) is
        // the team's map selector. Do not load scenes on RoundFinished.
        public event Action<int> MatchFinished;
        private void Awake()
        {
            if (Active != null && Active != this)
            { Debug.LogError("Only one RoundManager per scene is supported.", this); enabled = false; return; }
            Active = this;
        }
        private void OnDestroy() { if (Active == this) Active = null; }
        [SerializeField, Min(1)] private int countdownSeconds = 5;
        [SerializeField, Min(1)] private int intermissionSeconds = 4;
        [SerializeField] private Transform[] spawnPoints;
        private RoundState state;
        private float nextTick;
        private int localReportedRound = -1;

        public event Action StateChanged;
        public RoundPhase Phase => state?.Phase ?? RoundPhase.Waiting;
        public int RoundNumber => state?.Number ?? 0;
        public int WinnerActor => state?.Winner ?? 0;
        public int AliveCount => state?.Alive.Length ?? 0;
        public bool HasState => state != null;
        public int SpawnCapacity => spawnPoints?.Length ?? 0;
        public bool HasValidSpawns => SpawnCapacity >= 2 && spawnPoints.All(point => point != null) &&
            spawnPoints.Distinct().Count() == SpawnCapacity;
        public int ScoreOf(int actor) => state?.ScoreOf(actor) ?? 0;
        public bool IsAlive(int actor) => state != null && Array.IndexOf(state.Alive, actor) >= 0;
        public bool CanLocalPlay => PhotonNetwork.InRoom &&
            CanActorPlay(PhotonNetwork.LocalPlayer.ActorNumber) && localReportedRound != RoundNumber;
        public bool CanActorPlay(int actor) => PhotonNetwork.InRoom && Phase == RoundPhase.Playing &&
            IsAlive(actor) && PhotonNetwork.CurrentRoom.GetPlayer(actor) is Player player &&
            !player.IsInactive && (!useCombatHealth || HasPositiveCombatHealth(actor));

        // INTEGRATION: PlayerHealth currently publishes player_health_<actor>.
        // Its owner must opt into RoundCombatContext and publish per-round values.
        // Missing/invalid health is never treated as an elimination or as readiness.
        public static string HealthKey(int actor, int round) => $"player_health_{actor}_r{round}";
        internal static string CombatReadyKey(int actor, int round) => $"sh.combatReady.{actor}.{round}";

        private bool TryGetCombatHealth(int actor, out float health)
        {
            health = 0f;
            if (!PhotonNetwork.InRoom || !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                HealthKey(actor, RoundNumber), out object value) || value is not float hp ||
                float.IsNaN(hp) || float.IsInfinity(hp) || hp < 0f) return false;
            health = hp;
            return true;
        }

        private bool IsCombatDead(int actor) => TryGetCombatHealth(actor, out float hp) && hp == 0f;
        private bool HasPositiveCombatHealth(int actor) => TryGetCombatHealth(actor, out float hp) && hp > 0f;
        internal bool HasCombatReset(int actor) => HasPositiveCombatHealth(actor) &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(CombatReadyKey(actor, RoundNumber),
                out object value) && value is bool ready && ready;

        public bool CanActorPrepare(int actor, int round) => PhotonNetwork.InRoom &&
            Phase == RoundPhase.Countdown && round == RoundNumber && IsAlive(actor) &&
            PhotonNetwork.CurrentRoom.GetPlayer(actor) is Player player && !player.IsInactive;

        public float SecondsRemaining => state != null &&
            (Phase == RoundPhase.Countdown || Phase == RoundPhase.RoundEnded) ?
            Mathf.Max(0, unchecked(state.Deadline - PhotonNetwork.ServerTimestamp) / 1000f) : 0;

        public static Hashtable InitialRoomProperties(bool combatMode = false)
        {
            Hashtable properties = Encode(RoundState.Initial);
            properties[CombatModeKey] = combatMode;
            return properties;
        }

        private static Hashtable Encode(RoundState value) => new()
        {
            { RevisionKey, value.Revision },
            { StateKey, new object[] { value.Number, (int)value.Phase, value.Deadline,
                value.Winner, value.Actors, value.Scores, value.Alive, value.Participants } }
        };

        private void Start() => ReadState();
        public override void OnJoinedRoom()
        {
            localReportedRound = -1;
            ReadState();
        }
        public override void OnRoomPropertiesUpdate(Hashtable changed)
        {
            if (changed.ContainsKey(RevisionKey) || changed.ContainsKey(StateKey) || changed.ContainsKey(CombatModeKey)) ReadState();
        }
        public override void OnMasterClientSwitched(Player newMaster) { ReadState(); nextTick = 0; }
        public override void OnPlayerEnteredRoom(Player player) => nextTick = 0;
        public override void OnPlayerLeftRoom(Player player) => nextTick = 0;
        public override void OnPlayerPropertiesUpdate(Player player, Hashtable changed) => nextTick = 0;
        public override void OnLeftRoom() => ClearState();
        public override void OnDisconnected(DisconnectCause cause) => ClearState();

        private void ClearState()
        {
            state = null;
            localReportedRound = -1;
            StateChanged?.Invoke();
        }

        internal void ReadState()
        {
            if (!PhotonNetwork.InRoom) return;
            Hashtable props = PhotonNetwork.CurrentRoom.CustomProperties;
            if (!props.TryGetValue(CombatModeKey, out object mode) || mode is not bool combat || combat != useCombatHealth ||
                !props.TryGetValue(RevisionKey, out object rev) || rev is not int revision ||
                !props.TryGetValue(StateKey, out object raw) || raw is not object[] a || a.Length != 8 ||
                a[0] is not int number || a[1] is not int phase || a[2] is not int deadline ||
                a[3] is not int winner || a[4] is not int[] actors || a[5] is not int[] scores ||
                a[6] is not int[] alive || a[7] is not int[] participants || actors.Length != scores.Length ||
                !Enum.IsDefined(typeof(RoundPhase), phase)) return;
            if (state != null && state.Revision >= revision) return;
            RoundPhase previousPhase = Phase;
            int previousNumber = RoundNumber;
            state = new RoundState(revision, number, (RoundPhase)phase, deadline, winner, actors, scores, alive, participants);
            StateChanged?.Invoke();
            if (previousPhase != state.Phase || previousNumber != state.Number)
            {
                if (state.Phase == RoundPhase.Countdown) RoundPreparing?.Invoke(number);
                if (state.Phase == RoundPhase.Playing) RoundStarted?.Invoke(number);
                if (state.Phase == RoundPhase.RoundEnded || state.Phase == RoundPhase.MatchEnded)
                    RoundFinished?.Invoke(number, winner);
                if (state.Phase == RoundPhase.MatchEnded) MatchFinished?.Invoke(winner);
            }
        }

        private void Update()
        {
            if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || state == null ||
                !HasValidSpawns || state.Phase == RoundPhase.MatchEnded || Time.unscaledTime < nextTick) return;
            // Only the Master evaluates transitions. CAS prevents duplicate scoring
            // even if an old Master and a new Master propose the same revision.
            nextTick = Time.unscaledTime + 0.2f;
            Player[] connected = PhotonNetwork.PlayerList.Where(IsReady).ToArray();
            int[] actors = connected.Select(p => p.ActorNumber).ToArray();
            int[] dead = connected.Where(p => useCombatHealth ? IsCombatDead(p.ActorNumber) :
                p.CustomProperties.TryGetValue(DeadRoundKey, out object value) &&
                value is int round && round == state.Number).Select(p => p.ActorNumber).ToArray();
            bool prepared = state.Phase != RoundPhase.Countdown || connected.Where(p =>
                Array.IndexOf(state.Participants, p.ActorNumber) >= 0).All(p =>
                p.CustomProperties.TryGetValue(PreparedKey, out object value) && value is int round && round == state.Number &&
                (!useCombatHealth || HasCombatReset(p.ActorNumber)));
            RoundState next = state.Advance(PhotonNetwork.ServerTimestamp, actors, dead,
                countdownSeconds * 1000, intermissionSeconds * 1000, prepared);
            if (next != null)
                PhotonNetwork.CurrentRoom.SetCustomProperties(Encode(next),
                    new Hashtable { { RevisionKey, state.Revision } });
        }

        public static bool SetLocalReady(bool ready)
        {
            if (PhotonNetwork.LocalPlayer == null) return false;
            return PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable
            {
                { ReadyKey, ready },
                { DeadRoundKey, -1 },
                { PreparedKey, -1 }
            });
        }

        private static bool IsReady(Player player)
        {
            return !player.IsInactive &&
                player.CustomProperties.TryGetValue(ReadyKey, out object ready) &&
                ready is bool value && value;
        }

        // Test-only elimination. Combat mode reads health written by the Master instead.
        public bool ReportLocalElimination()
        {
            if (useCombatHealth || !CanLocalPlay) return false;
            if (!PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { DeadRoundKey, RoundNumber } }))
                return false;
            localReportedRound = RoundNumber;
            StateChanged?.Invoke();
            return true;
        }

        public bool ConfirmLocalSpawn(int round)
        {
            if (!PhotonNetwork.InRoom || Phase != RoundPhase.Countdown || round != RoundNumber ||
                !IsAlive(PhotonNetwork.LocalPlayer.ActorNumber)) return false;
            return PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { PreparedKey, round } });
        }

        public bool TryGetSpawn(int actor, out Pose pose)
        {
            pose = default;
            if (!HasValidSpawns || !PhotonNetwork.InRoom) return false;
            int[] roster = state != null && (Phase == RoundPhase.Countdown || Phase == RoundPhase.Playing) &&
                Array.IndexOf(state.Participants, actor) >= 0
                ? state.Participants : PhotonNetwork.PlayerList.Where(p => !p.IsInactive)
                    .Select(p => p.ActorNumber).OrderBy(id => id).ToArray();
            int index = Array.IndexOf(roster, actor);
            if (index < 0 || index >= SpawnCapacity) return false;
            Transform point = spawnPoints[index];
            pose = new Pose(point.position, point.rotation);
            return true;
        }
    }
}
