using Photon.Pun;
using Photon.Realtime;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using Shooter.Flow;
using Shooter.Players;
using Shooter.Rounds;
using UnityEngine;
using UnityEngine.Localization.Settings;


namespace Shooter.Chat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView), typeof(Recorder))]
    public sealed class PlayerProximityVoice : MonoBehaviourPun
    {
        [SerializeField, Min(0.1f)] private float minimumDistance = 2f;
        [SerializeField, Min(1f)] private float maximumDistance = 20f;
        [SerializeField, Range(1f, 2f)] private float remotePlaybackGain = 1.5f;

        private const float RefreshInterval = 0.2f;
        private const float RetryInterval = 5f;
        private const int MaxRetries = 3;

        private ShooterPlayer player;
        private Recorder recorder;
        private Speaker speaker;
        private AudioSource audioSource;

        private PunVoiceClient voiceClient;
        private PhotonVoiceView voiceView;

        private float nextRefresh;
        private float nextLink;
        private float nextConnectRetry;
        private float nextMicRetry;

        private int connectRetries;
        private int micRetries;
        private bool isLocal;
        private VoicePlaybackGain playbackGain;

        private static string statusKey = "VoiceWaitingAvatar";

        public static string LocalStatus
        {
            get
            {
                if (!LocalizationSettings.InitializationOperation.IsDone)
                {
                    return string.Empty;
                }

                return LocalizationSettings.StringDatabase.GetLocalizedString(
                    "UI", statusKey);
            }
        }

        private void Awake()
        {
            player = GetComponent<ShooterPlayer>();
            recorder = GetComponent<Recorder>();
            // Match PhotonVoiceView's lookup for both head-mounted and legacy root speakers.
            speaker = GetComponentInChildren<Speaker>(true);
            if (speaker == null)
            {
                Debug.LogError("Missing Photon Voice speaker.", this);
                enabled = false;
                return;
            }

            audioSource = speaker.GetComponent<AudioSource>();
            playbackGain = speaker.gameObject.AddComponent<VoicePlaybackGain>();

            recorder.TransmitEnabled = false;
            recorder.RecordingEnabled = false;
            recorder.RecordWhenJoined = false;
            recorder.UseMicrophoneTypeFallback = true;

            audioSource.spatialBlend = 1f;
            audioSource.spread = 0f;
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.minDistance = minimumDistance;
            audioSource.maxDistance = Mathf.Max(minimumDistance + 0.1f, maximumDistance);
            audioSource.dopplerLevel = 0f;
            audioSource.mute = true;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + RefreshInterval;

            ShooterSceneFlow flow = ShooterSceneFlow.Active;

            bool active = flow != null && PhotonNetwork.InRoom && player != null && player.IsInitialized && photonView.ViewID > 0 && photonView.Owner != null && !photonView.Owner.IsInactive;

            if (!active)
            {
                StopVoice();

                return;
            }

            isLocal = photonView.IsMine && photonView.OwnerActorNr == PhotonNetwork.LocalPlayer.ActorNumber;

            if (voiceClient == null)
            {
                voiceClient = flow.GetComponentInChildren<PunVoiceClient>();
            }

            if (voiceClient == null)
            {
                StopVoice();

                SetStatus("VoiceClientNotFound");
                return;
            }

            if (voiceView == null)
            {
                voiceView = GetComponent<PhotonVoiceView>();

                if (voiceView == null)
                {
                    voiceView = gameObject.AddComponent<PhotonVoiceView>();
                }

                return;
            }

            bool joined = voiceClient.Client != null && voiceClient.Client.InRoom && voiceClient.Client.CurrentRoom != null && voiceClient.Client.CurrentRoom.Name == PhotonNetwork.CurrentRoom.Name + PunVoiceClient.VoiceRoomNameSuffix;

            if (!joined)
            {
                StopVoice();

                if (isLocal)
                {
                    RetryConnection();

                    SetStatus("VoiceConnecting");
                }

                return;
            }

            connectRetries = 0;

            bool audible = !flow.IsBusy && CanSpeak(flow);

            audioSource.mute = isLocal || !audible;
            playbackGain.Gain = !isLocal && audible ? remotePlaybackGain : 1f;

            if (!isLocal)
            {
                if (!speaker.IsLinked && Time.unscaledTime >= nextLink)
                {
                    nextLink = Time.unscaledTime + 1f;

                    voiceClient.AddSpeaker(speaker, photonView.ViewID);
                }

                return;
            }

            if (voiceView.RecorderInUse != recorder)
            {
                SetStatus("VoiceWaitingRecorder");
                return;
            }

            recorder.TransmitEnabled = audible;

            if (!recorder.RecordingEnabled)
            {
                recorder.RecordingEnabled = true;

                nextMicRetry = Time.unscaledTime + RetryInterval;
            }

            if (recorder.LevelMeter == null)
            {
                RetryMicrophone();

                SetStatus("VoiceNoMicrophone");
                return;
            }

            micRetries = 0;

            if (!audible)
            {
                SetStatus("VoiceStandby");
            }
            else if (recorder.IsCurrentlyTransmitting)
            {
                SetStatus("VoiceTransmitting");
            }
            else
            {
                SetStatus("VoiceConnected");
            }
        }

        private void RetryConnection()
        {
            if (connectRetries >= MaxRetries || Time.unscaledTime < nextConnectRetry)
            {
                return;
            }

            if (voiceClient.ClientState != ClientState.Disconnected && voiceClient.ClientState != ClientState.PeerCreated)
            {
                return;
            }

            nextConnectRetry = Time.unscaledTime + RetryInterval;
            connectRetries++;

            voiceClient.ConnectAndJoinRoom();
        }

        private void RetryMicrophone()
        {
            if (micRetries >= MaxRetries || Time.unscaledTime < nextMicRetry)
            {
                return;
            }

            nextMicRetry = Time.unscaledTime + RetryInterval;
            micRetries++;

            recorder.RestartRecording();

            if (micRetries == MaxRetries)
            {
                Debug.LogWarning("Voice capture unavailable. Check the default microphone and OS permissions.", this);
            }
        }

        private bool CanSpeak(ShooterSceneFlow flow)
        {
            if (player.IsLobbyAvatar)
            {
                return flow.IsLobbyActive;
            }

            RoundManager rounds = RoundManager.Active;

            return flow.CanRunRounds && rounds != null && rounds.IsAlive(photonView.OwnerActorNr) && (rounds.Phase == RoundPhase.Countdown || rounds.Phase == RoundPhase.Playing);
        }

        private void SetStatus(string key)
        {
            if (isLocal)
            {
                statusKey = key;
            }
        }

        private void StopVoice()
        {
            if (recorder != null)
            {
                recorder.TransmitEnabled = false;
                recorder.RecordingEnabled = false;
            }

            if (audioSource != null)
            {
                audioSource.mute = true;
            }

            if (playbackGain != null)
            {
                playbackGain.Gain = 1f;
            }
        }

        private void OnDisable()
        {
            StopVoice();

            SetStatus("VoiceWaitingAvatar");
        }
    }
}
