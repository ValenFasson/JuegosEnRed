using Photon.Pun;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using Shooter.Flow;
using Shooter.Players;
using Shooter.Rounds;
using UnityEngine;

namespace Shooter.Chat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView), typeof(Recorder), typeof(Speaker))]
    [RequireComponent(typeof(AudioSource))]
    public sealed class PlayerProximityVoice : MonoBehaviourPun
    {
        [SerializeField, Min(0.1f)] private float minimumDistance = 2f;
        [SerializeField, Min(1f)] private float maximumDistance = 20f;

        private ShooterPlayer player;
        private Recorder recorder;
        private AudioSource speaker;

        private float nextRefresh;

        private void Awake()
        {
            player = GetComponent<ShooterPlayer>();
            recorder = GetComponent<Recorder>();
            speaker = GetComponent<AudioSource>();

            recorder.RecordingEnabled = false;
            recorder.TransmitEnabled = false;

            speaker.spatialBlend = 1f;
            speaker.rolloffMode = AudioRolloffMode.Linear;
            speaker.minDistance = minimumDistance;
            speaker.maxDistance = Mathf.Max(minimumDistance + 0.1f, maximumDistance);
            speaker.dopplerLevel = 0f;
            speaker.mute = true;

            if (ShooterSceneFlow.Active == null || player == null)
            {
                enabled = false;

                return;
            }

            if (GetComponent<PhotonVoiceView>() == null)
            {
                gameObject.AddComponent<PhotonVoiceView>();
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + 0.2f;

            bool inRoom = PhotonNetwork.InRoom && player.IsInitialized && photonView.Owner != null && !photonView.Owner.IsInactive;
            bool owner = inRoom && photonView.OwnerActorNr == PhotonNetwork.LocalPlayer.ActorNumber && photonView.IsMine;
            bool audible = inRoom && CanSpeak();

            recorder.TransmitEnabled = owner && audible;
            recorder.RecordingEnabled = owner;

            speaker.mute = !audible || owner;
        }

        private bool CanSpeak()
        {
            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            if (flow == null || flow.IsBusy)
            {
                return false;
            }

            if (player.IsLobbyAvatar)
            {
                return flow.IsLobbyActive;
            }

            RoundManager rounds = RoundManager.Active;

            return flow.CanRunRounds && rounds != null && rounds.IsAlive(photonView.OwnerActorNr) && (rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.Playing);
        }

        private void OnDisable()
        {
            if (recorder != null)
            {
                recorder.TransmitEnabled = false;
                recorder.RecordingEnabled = false;
            }

            if (speaker != null)
            {
                speaker.mute = true;
            }
        }
    }
}
