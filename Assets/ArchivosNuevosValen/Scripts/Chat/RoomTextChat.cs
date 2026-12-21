using System;
using System.Collections.Generic;
using System.Text;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace Shooter.Chat
{
    [DisallowMultipleComponent]
    public sealed class RoomTextChat : MonoBehaviourPunCallbacks, IOnEventCallback
    {
        private const byte MessageEvent = 71;

        private const int MaxLength = 200;
        private const int HistoryLimit = 50;
        private const int MaxTimestampDifference = 60000;

        private const float SendInterval = 0.4f;

        [SerializeField] private TMP_InputField input;
        [SerializeField] private TMP_Text history;
        [SerializeField] private ScrollRect historyScroll;
        [SerializeField] private GameObject chatPanel;
        [SerializeField, Min(1f)] private float messageVisibilitySeconds = 5f;

        private static readonly List<Message> messages = new List<Message>();
        private static readonly Dictionary<int, int> lastSequence = new Dictionary<int, int>();
        private readonly StringBuilder builder = new StringBuilder();

        private static int sequence;
        private static float nextSend;
        private static Room sessionRoom;
        private bool editing;
        private Locale placeholderLocale;
        private float visibleUntil;

        public static bool IsEditing { get; private set; }

        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;

        private readonly struct Message
        {
            public readonly int Sender;
            public readonly int Timestamp;
            public readonly int Sequence;
            public readonly string Name;
            public readonly string Text;

            public Message(int sender, int timestamp, int sequence, string name, string text)
            {
                Sender = sender;
                Timestamp = timestamp;
                Sequence = sequence;
                Name = name;
                Text = text;
            }
        }

        private void Awake()
        {
            if (history != null)
            {
                history.richText = false;
            }

            if (chatPanel == null && historyScroll != null)
            {
                chatPanel = historyScroll.gameObject;
            }

            if (chatPanel != null)
            {
                chatPanel.SetActive(false);
            }

            if (input == null)
            {
                return;
            }

            input.characterLimit = MaxLength;
            input.lineType = TMP_InputField.LineType.SingleLine;

            input.gameObject.SetActive(false);
        }

        private void Start()
        {
            if (PhotonNetwork.InRoom && sessionRoom != PhotonNetwork.CurrentRoom)
            {
                ClearSession();

                sessionRoom = PhotonNetwork.CurrentRoom;
            }

            Refresh();
        }

        public override void OnEnable()
        {
            base.OnEnable();

            if (input != null)
            {
                input.onSubmit.AddListener(Submit);
            }
        }

        public override void OnDisable()
        {
            if (input != null)
            {
                input.onSubmit.RemoveListener(Submit);
            }

            if (editing)
            {
                CloseInput();
            }

            base.OnDisable();
        }

        public override void OnJoinedRoom()
        {
            ResetChat();

            sessionRoom = PhotonNetwork.CurrentRoom;
        }

        public override void OnLeftRoom()
        {
            ResetChat();
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            ResetChat();
        }

        private void Update()
        {
            if (!PhotonNetwork.InRoom)
            {
                return;
            }

            bool blocked = Shooter.Flow.SceneLoadingOverlay.IsVisible || Shooter.Flow.ShooterFlowHud.IsLeaveOpen || (Shooter.Flow.ShooterSceneFlow.Active != null && Shooter.Flow.ShooterSceneFlow.Active.IsBusy);

            if (blocked)
            {
                if (editing)
                {
                    CloseInput();
                }

                SetHistoryVisible(false);

                return;
            }

            if (Keyboard.current != null && input != null)
            {
                if (editing && Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    CloseInput();
                }
                else if (!editing && !Keyboard.current.escapeKey.wasPressedThisFrame && Keyboard.current.tKey.wasPressedThisFrame)
                {
                    OpenInput();
                }
            }

            if (editing)
            {
                RefreshPlaceholder();
            }
            else
            {
                SetHistoryVisible(Time.unscaledTime < visibleUntil);
            }
        }

        private void SetHistoryVisible(bool visible)
        {
            if (chatPanel == null || chatPanel.activeSelf == visible)
            {
                return;
            }

            chatPanel.SetActive(visible);

            if (visible)
            {
                Refresh();
            }
        }

        private static string Localize(string key)
        {
            return LocalizationSettings.StringDatabase.GetLocalizedString("UI", key);
        }

        private void RefreshPlaceholder()
        {
            if (!LocalizationSettings.InitializationOperation.IsDone || input.placeholder is not TMP_Text hint)
                return;

            Locale locale = LocalizationSettings.SelectedLocale;
            if (locale == null || locale == placeholderLocale) return;

            hint.text = Localize("TypeMessage");
            placeholderLocale = locale;
        }

        private void OpenInput()
        {
            editing = true;
            IsEditing = true;

            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            SetHistoryVisible(true);

            input.gameObject.SetActive(true);

            Refresh();

            input.Select();
            input.ActivateInputField();
        }

        private void CloseInput()
        {
            editing = false;
            IsEditing = false;

            if (input != null)
            {
                input.text = string.Empty;

                input.DeactivateInputField();

                UnityEngine.EventSystems.EventSystem eventSystem = UnityEngine.EventSystems.EventSystem.current;

                if (eventSystem != null && eventSystem.currentSelectedGameObject != null && eventSystem.currentSelectedGameObject.transform.IsChildOf(input.transform))
                {
                    eventSystem.SetSelectedGameObject(null);
                }

                input.gameObject.SetActive(false);
            }

            SetHistoryVisible(Time.unscaledTime < visibleUntil);

            bool restoreCursor = PhotonNetwork.InRoom && !Shooter.Flow.ShooterFlowHud.IsLeaveOpen && !Shooter.Flow.SceneLoadingOverlay.IsVisible;

            Cursor.lockState = restoreCursor ? previousCursorLock : CursorLockMode.None;
            Cursor.visible = !restoreCursor || previousCursorVisibility;
        }

        private void Submit(string value)
        {
            if (!editing)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(value) || TrySend(value))
            {
                CloseInput();
            }
            else if (input != null)
            {
                input.Select();
                input.ActivateInputField();
            }
        }

        public bool TrySend(string text)
        {
            if (!PhotonNetwork.InRoom || string.IsNullOrWhiteSpace(text) || Time.unscaledTime < nextSend)
            {
                return false;
            }

            text = text.Trim();

            if (text.Length > MaxLength)
            {
                return false;
            }

            int next = sequence + 1;

            object[] data = { PhotonNetwork.ServerTimestamp, next, text };

            RaiseEventOptions options = new RaiseEventOptions
            {
                Receivers = ReceiverGroup.All,
                CachingOption = EventCaching.DoNotCache
            };

            if (!PhotonNetwork.RaiseEvent(MessageEvent, data, options, SendOptions.SendReliable))
            {
                return false;
            }

            sequence = next;
            nextSend = Time.unscaledTime + SendInterval;

            return true;
        }

        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent.Code != MessageEvent || !PhotonNetwork.InRoom)
            {
                return;
            }

            if (photonEvent.CustomData is not object[] data || data.Length != 3)
            {
                return;
            }

            if (data[0] is not int timestamp || data[1] is not int serial || data[2] is not string text)
            {
                return;
            }

            if (serial <= 0 || string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
            {
                return;
            }

            int actor = photonEvent.Sender;

            Player sender = PhotonNetwork.CurrentRoom.GetPlayer(actor);

            if (sender == null || !IsValidSequence(actor, serial) || !IsValidTimestamp(timestamp))
            {
                return;
            }

            string playerName = string.IsNullOrWhiteSpace(sender.NickName) ? $"Player {actor}" : sender.NickName;

            lastSequence[actor] = serial;

            messages.Add(new Message(actor, timestamp, serial, playerName, text.Trim()));

            messages.Sort(CompareMessages);

            if (messages.Count > HistoryLimit)
            {
                messages.RemoveAt(0);
            }

            if (actor != PhotonNetwork.LocalPlayer.ActorNumber)
            {
                visibleUntil = Time.unscaledTime + messageVisibilitySeconds;
            }

            Refresh();
        }

        private bool IsValidSequence(int actor, int serial)
        {
            return !lastSequence.TryGetValue(actor, out int previous) || serial > previous;
        }

        private static bool IsValidTimestamp(int timestamp)
        {
            long difference = unchecked(PhotonNetwork.ServerTimestamp - timestamp);

            return Math.Abs(difference) <= MaxTimestampDifference;
        }

        private static int CompareMessages(Message first, Message second)
        {
            int time = unchecked(first.Timestamp - second.Timestamp);

            if (time != 0)
            {
                return time;
            }

            int sender = first.Sender.CompareTo(second.Sender);

            if (sender != 0)
            {
                return sender;
            }

            return first.Sequence.CompareTo(second.Sequence);
        }

        private void ResetChat()
        {
            ClearSession();

            visibleUntil = 0f;

            if (editing)
            {
                CloseInput();
            }

            SetHistoryVisible(false);
        }

        internal static void ClearSession()
        {
            messages.Clear();
            lastSequence.Clear();

            nextSend = 0f;

            sessionRoom = null;
        }

        private void Refresh()
        {
            if (history == null || (chatPanel != null && !chatPanel.activeInHierarchy))
            {
                return;
            }

            builder.Clear();

            foreach (Message message in messages)
            {
                TimeSpan clock = TimeSpan.FromMilliseconds(unchecked((uint)message.Timestamp));

                string playerName = Sanitize(message.Name);
                string text = Sanitize(message.Text);

                builder.Append('[').Append(clock.ToString(@"hh\:mm\:ss")).Append("] ").Append(playerName).Append(": ").AppendLine(text);
            }

            history.text = builder.ToString();

            if (historyScroll != null)
            {
                Canvas.ForceUpdateCanvases();

                historyScroll.verticalNormalizedPosition = 0f;
            }
        }

        private static string Sanitize(string value)
        {
            return value.Replace('\n', ' ').Replace('\r', ' ');
        }
    }
}