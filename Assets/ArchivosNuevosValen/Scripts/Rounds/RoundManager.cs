using System;
using System.Linq;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using Shooter.Flow;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace Shooter.Rounds
{
    [DisallowMultipleComponent]
    public sealed class RoundManager : MonoBehaviourPunCallbacks
    {
        internal const string RevisionKey = "sh.rev";
        internal const string CombatModeKey = "sh.combat";

        private const string ReplayKey = "sh.finalReplay";
        private int replayDeadline;
        internal bool MatchPoint { get; private set; }
        internal int ReplayVictim { get; private set; }
        internal float ReplayRemaining => Phase == RoundPhase.MatchEnded && ReplayVictim > 0 && PhotonNetwork.InRoom
            ? Mathf.Max(0, unchecked(replayDeadline - PhotonNetwork.ServerTimestamp) / 1000f) : 0;

        private const string StateKey = "sh.state";
        private const string DeadRoundKey = "sh.deadRound";
        private const string ReadyKey = "sh.ready";
        private const string PreparedKey = "sh.prepared";

        private const float TickInterval = 0.2f;

        public const int TargetScore = RoundState.TargetScore;

        [SerializeField] private bool useCombatHealth;
        [SerializeField, Min(1)] private int countdownSeconds = 5;
        [SerializeField, Min(1)] private int intermissionSeconds = 4;
        [SerializeField] private Transform[] spawnPoints;

        private RoundState state;

        private float nextTick;
        private int localReportedRound = -1;

        public static RoundManager Active { get; private set; }

        public event Action StateChanged;
        public event Action<int> RoundPreparing;
        public event Action<int> RoundStarted;
        public event Action<int, int> RoundFinished;
        public event Action<int> MatchFinished;

        public bool UsesCombatHealth => useCombatHealth;
        public bool HasState => state != null;

        public RoundPhase Phase => state?.Phase ?? RoundPhase.Waiting;

        public int RoundNumber => state?.Number ?? 0;
        public int WinnerActor => state?.Winner ?? 0;
        public int AliveCount => state?.Alive.Length ?? 0;

        public bool IsParticipant(int actor) => state != null && Array.IndexOf(state.Participants, actor) >= 0;

        public IEnumerable<MatchPlayerResult> Results
        {
            get
            {
                if (state == null)
                {
                    yield break;
                }

                RoundState snapshot = state;

                for (int i = 0; i < snapshot.Actors.Length; i++)
                {
                    yield return new MatchPlayerResult(snapshot.Actors[i], snapshot.Statistics.Names[i], snapshot.Statistics.Kills[i], snapshot.Statistics.Deaths[i], snapshot.Scores[i]);
                }
            }
        }
        public int SpawnCapacity => spawnPoints?.Length ?? 0;

        public bool HasValidSpawns => SpawnCapacity >= 2 && spawnPoints.All(point => point != null) && spawnPoints.Distinct().Count() == SpawnCapacity;

        public bool CanLocalPlay => PhotonNetwork.InRoom && CanActorPlay(PhotonNetwork.LocalPlayer.ActorNumber) && localReportedRound != RoundNumber;

        public float SecondsRemaining => GetRemainingSeconds();

        public float CountdownDuration => Mathf.Max(1, countdownSeconds);

        private void Awake()
        {
            if (Active != null && Active != this)
            {
                Debug.LogError("Only one RoundManager per scene is supported.", this);

                enabled = false;

                return;
            }

            Active = this;
            if (useCombatHealth) gameObject.AddComponent<FinalKillcam>();
        }

        private void Start()
        {
            ReadState();
        }

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Read input every frame, before the throttled network tick.
            if (UnityEngine.InputSystem.Keyboard.current?.f8Key.wasPressedThisFrame == true &&
                PhotonNetwork.InRoom && !Shooter.Chat.RoomTextChat.IsEditing && !ShooterFlowHud.IsLeaveOpen)
            {
                if (!PhotonNetwork.IsMasterClient)
                {
                    Debug.LogWarning("[Debug] Presioná F8 en el Master Client para ganar la partida.");
                }
                else if (ShooterSceneFlow.Active != null && CanRunRounds())
                {
                    RoundState win = state?.DebugWinMatch(PhotonNetwork.LocalPlayer.ActorNumber);
                    if (win != null)
                    {
                        PublishState(win);
                        nextTick = Time.unscaledTime + TickInterval;
                        return;
                    }
                }
            }
#endif
            if (!CanAdvance())
            {
                return;
            }

            nextTick = Time.unscaledTime + TickInterval;

            Player[] connected = PhotonNetwork.PlayerList.Where(IsReady).ToArray();

            int[] actors = connected.Select(player => player.ActorNumber).ToArray();
            int[] dead = GetDeadActors();

            bool prepared = ArePlayersPrepared(connected);

            Dictionary<int, string> names = connected.ToDictionary(player => player.ActorNumber, player => player.NickName);

            Dictionary<int, int> killers = new Dictionary<int, int>();

            if (useCombatHealth)
            {
                foreach (int victim in dead)
                {
                    if (RoundCombatContext.TryGetKiller(victim, RoundCombatContext.MatchIndex, RoundNumber, out int killer))
                    {
                        killers[victim] = killer;
                    }
                }
            }

            RoundState next = state.Advance(PhotonNetwork.ServerTimestamp, actors, dead, countdownSeconds * 1000, intermissionSeconds * 1000, prepared, names, killers);

            if (next != null)
            {
                // Solo la ultima eliminacion de este tick puede decidir la partida.
                // F8, desconexiones y victorias sin disparo no generan una repeticion.
                int victim = 0;
                if (next.Phase == RoundPhase.MatchEnded && useCombatHealth &&
                    FinalKillcam.TryReadShot(next.Winner, next.Number, out var shot) &&
                    Array.IndexOf(dead, shot.Victim) >= 0 && killers.TryGetValue(shot.Victim, out int killer) &&
                    killer == next.Winner && state.Alive.All(actor => actors.Contains(actor)))
                    victim = shot.Victim;
                PublishState(next, victim);
            }
        }

        private void OnDestroy()
        {
            if (Active == this)
            {
                Active = null;
            }
        }

        private bool CanAdvance()
        {
            if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || state == null || Time.unscaledTime < nextTick)
            {
                return false;
            }

            if (!HasValidSpawns || Phase == RoundPhase.MatchEnded)
            {
                return false;
            }

            return CanRunRounds();
        }

        private static bool CanRunRounds()
        {
            return ShooterSceneFlow.Active == null || ShooterSceneFlow.Active.CanRunRounds;
        }

        public int ScoreOf(int actor)
        {
            return state?.ScoreOf(actor) ?? 0;
        }

        public bool IsAlive(int actor)
        {
            return state != null && Array.IndexOf(state.Alive, actor) >= 0;
        }

        public bool CanActorPlay(int actor)
        {
            if (!PhotonNetwork.InRoom || Phase != RoundPhase.Playing || !CanRunRounds() || !IsAlive(actor))
            {
                return false;
            }

            Player player = PhotonNetwork.CurrentRoom.GetPlayer(actor);

            if (player == null || player.IsInactive)
            {
                return false;
            }

            return !useCombatHealth || !IsCombatDead(actor);
        }

        public bool CanActorPrepare(int actor, int round)
        {
            if (!PhotonNetwork.InRoom || Phase != RoundPhase.Countdown || !CanRunRounds() || round != RoundNumber || !IsAlive(actor))
            {
                return false;
            }

            Player player = PhotonNetwork.CurrentRoom.GetPlayer(actor);

            return player != null && !player.IsInactive;
        }

        private bool IsCombatDead(int actor)
        {
            return RoundCombatContext.IsEliminated(actor, RoundCombatContext.MatchIndex, RoundNumber);
        }

        internal bool HasCombatReset(int actor)
        {
            return RoundCombatContext.IsResetConfirmed(actor, RoundCombatContext.MatchIndex, RoundNumber);
        }

        private int[] GetDeadActors()
        {
            if (useCombatHealth)
            {
                return state.Alive.Where(IsCombatDead).ToArray();
            }

            return state.Alive.Where(actor =>
            {
                Player player = PhotonNetwork.CurrentRoom.GetPlayer(actor);

                return player != null && HasReportedDeath(player);
            }).ToArray();
        }

        private bool HasReportedDeath(Player player)
        {
            return player.CustomProperties.TryGetValue(DeadRoundKey, out object value) && value is int round && round == RoundNumber;
        }

        private bool ArePlayersPrepared(Player[] connected)
        {
            if (Phase != RoundPhase.Countdown)
            {
                return true;
            }

            foreach (Player player in connected)
            {
                if (Array.IndexOf(state.Participants, player.ActorNumber) < 0)
                {
                    continue;
                }

                if (!IsPlayerPrepared(player))
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsPlayerPrepared(Player player)
        {
            if (!player.CustomProperties.TryGetValue(PreparedKey, out object value) || value is not int round || round != RoundNumber)
            {
                return false;
            }

            return !useCombatHealth || HasCombatReset(player.ActorNumber);
        }

        private float GetRemainingSeconds()
        {
            if (state == null || (Phase != RoundPhase.Countdown && Phase != RoundPhase.RoundEnded))
            {
                return 0f;
            }

            return Mathf.Max(0f, unchecked(state.Deadline - PhotonNetwork.ServerTimestamp) / 1000f);
        }

        public static Hashtable InitialRoomProperties(bool combatMode = false)
        {
            Hashtable properties = Encode(RoundState.Initial);

            properties[CombatModeKey] = combatMode;

            return properties;
        }

        private static Hashtable Encode(RoundState value)
        {
            object[] data = { value.Number, (int)value.Phase, value.Deadline, value.Winner, value.Actors, value.Scores, value.Alive, value.Participants, value.Statistics.Names, value.Statistics.Kills, value.Statistics.Deaths };

            return new Hashtable
            {
                { RevisionKey, value.Revision },
                { StateKey, data }
            };
        }

        private void PublishState(RoundState next, int victim = 0)
        {
            Hashtable expected = new Hashtable
            {
                { RevisionKey, state.Revision }
            };

            if (!ShooterSceneFlow.GuardRoundWrite(expected))
            {
                return;
            }

            Hashtable update = Encode(next);
            if (next.Phase == RoundPhase.MatchEnded)
            {
                int end = unchecked(PhotonNetwork.ServerTimestamp + FinalKillcam.DurationMs);
                update[ReplayKey] = new[] { victim, end };
            }
            PhotonNetwork.CurrentRoom.SetCustomProperties(update, expected);
        }

        internal void ReadState()
        {
            if (!PhotonNetwork.InRoom)
            {
                return;
            }

            Hashtable properties = PhotonNetwork.CurrentRoom.CustomProperties;

            if (!properties.TryGetValue(CombatModeKey, out object mode) || mode is not bool combat || combat != useCombatHealth)
            {
                return;
            }

            if (!properties.TryGetValue(RevisionKey, out object rev) || rev is not int revision)
            {
                return;
            }

            if (!properties.TryGetValue(StateKey, out object raw) || raw is not object[] data || data.Length != 11)
            {
                return;
            }

            if (data[0] is not int number || data[1] is not int phase || data[2] is not int deadline || data[3] is not int winner)
            {
                return;
            }

            if (data[4] is not int[] actors || data[5] is not int[] scores || data[6] is not int[] alive || data[7] is not int[] participants)
            {
                return;
            }

            if (data[8] is not string[] names || data[9] is not int[] kills || data[10] is not int[] deaths)
            {
                return;
            }

            if (actors.Length != scores.Length || actors.Length != names.Length || actors.Length != kills.Length || actors.Length != deaths.Length || !Enum.IsDefined(typeof(RoundPhase), phase))
            {
                return;
            }

            if (state != null && state.Revision >= revision)
            {
                return;
            }

            RoundPhase previousPhase = Phase;
            int previousNumber = RoundNumber;

            state = new RoundState(revision, number, (RoundPhase)phase, deadline, winner, actors, scores, alive, participants, new MatchStatistics(names, kills, deaths));

            MatchPoint = Phase == RoundPhase.Playing && scores.Any(score => score == TargetScore - 1);
            ReplayVictim = 0;
            if (Phase == RoundPhase.MatchEnded && properties.TryGetValue(ReplayKey, out object replay) &&
                replay is int[] stamp && stamp.Length == 2)
            {
                ReplayVictim = stamp[0];
                replayDeadline = stamp[1];
            }

            StateChanged?.Invoke();

            if (previousPhase != Phase || previousNumber != RoundNumber)
            {
                NotifyPhaseChanged();
            }
        }

        private void NotifyPhaseChanged()
        {
            switch (Phase)
            {
                case RoundPhase.Countdown:
                    RoundPreparing?.Invoke(RoundNumber);
                    break;

                case RoundPhase.Playing:
                    RoundStarted?.Invoke(RoundNumber);
                    break;

                case RoundPhase.RoundEnded:
                    RoundFinished?.Invoke(RoundNumber, WinnerActor);
                    break;

                case RoundPhase.MatchEnded:
                    RoundFinished?.Invoke(RoundNumber, WinnerActor);
                    MatchFinished?.Invoke(WinnerActor);
                    break;
            }
        }

        public static bool SetLocalReady(bool ready)
        {
            if (PhotonNetwork.LocalPlayer == null)
            {
                return false;
            }

            Hashtable properties = new Hashtable
            {
                { ReadyKey, ready },
                { DeadRoundKey, -1 },
                { PreparedKey, -1 },
                { RoundCombatContext.OwnerReadyKey, new[] { -1, -1 } }
            };

            return PhotonNetwork.LocalPlayer.SetCustomProperties(properties);
        }

        internal static bool IsReady(Player player)
        {
            return !player.IsInactive && player.CustomProperties.TryGetValue(ReadyKey, out object ready) && ready is bool value && value;
        }

        public bool ReportLocalElimination()
        {
            if (useCombatHealth || !CanLocalPlay)
            {
                return false;
            }

            Hashtable properties = new Hashtable
            {
                { DeadRoundKey, RoundNumber }
            };

            if (!PhotonNetwork.LocalPlayer.SetCustomProperties(properties))
            {
                return false;
            }

            localReportedRound = RoundNumber;

            StateChanged?.Invoke();

            return true;
        }

        public bool ConfirmLocalSpawn(int round)
        {
            if (!PhotonNetwork.InRoom || !CanActorPrepare(PhotonNetwork.LocalPlayer.ActorNumber, round))
            {
                return false;
            }

            Hashtable properties = new Hashtable
            {
                { PreparedKey, round }
            };

            return PhotonNetwork.LocalPlayer.SetCustomProperties(properties);
        }

        public bool TryGetSpawn(int actor, out Pose pose)
        {
            pose = default;

            if (!HasValidSpawns || !PhotonNetwork.InRoom)
            {
                return false;
            }

            int[] roster = GetSpawnRoster(actor);

            int index = Array.IndexOf(roster, actor);

            if (index < 0 || index >= SpawnCapacity)
            {
                return false;
            }

            Transform point = spawnPoints[index];

            pose = new Pose(point.position, point.rotation);

            return true;
        }

        private int[] GetSpawnRoster(int actor)
        {
            if (state != null && (Phase == RoundPhase.Countdown || Phase == RoundPhase.Playing) && Array.IndexOf(state.Participants, actor) >= 0)
            {
                return state.Participants;
            }

            return PhotonNetwork.PlayerList.Where(player => !player.IsInactive).Select(player => player.ActorNumber).OrderBy(id => id).ToArray();
        }

        public override void OnJoinedRoom()
        {
            localReportedRound = -1;

            ReadState();
        }

        public override void OnRoomPropertiesUpdate(Hashtable changed)
        {
            if (changed.ContainsKey(RevisionKey) || changed.ContainsKey(StateKey) || changed.ContainsKey(CombatModeKey))
            {
                ReadState();
            }

            nextTick = 0f;
        }

        public override void OnMasterClientSwitched(Player newMaster)
        {
            ReadState();

            nextTick = 0f;
        }

        public override void OnPlayerEnteredRoom(Player player)
        {
            nextTick = 0f;
        }

        public override void OnPlayerLeftRoom(Player player)
        {
            nextTick = 0f;
        }

        public override void OnPlayerPropertiesUpdate(Player player, Hashtable changed)
        {
            nextTick = 0f;
        }

        public override void OnLeftRoom()
        {
            ClearState();
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            ClearState();
        }

        private void ClearState()
        {
            state = null;
            MatchPoint = false;
            ReplayVictim = 0;
            localReportedRound = -1;

            StateChanged?.Invoke();
        }
    }
}
