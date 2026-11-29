using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Shooter.Chat
{
    [DisallowMultipleComponent]
    public sealed class RoomTextChat : MonoBehaviourPunCallbacks, IOnEventCallback
    {
        private const byte MessageEvent = 71;
        private const int MaxLength = 200, HistoryLimit = 50;
        [SerializeField] private TMP_InputField input;
        [SerializeField] private TMP_Text history;
        [SerializeField] private ScrollRect historyScroll;
        private readonly List<Message> messages = new();
        private readonly Dictionary<int, int> lastSequence = new();
        private int sequence;
        private float nextSend;
        private bool editing;

        private readonly struct Message
        {
            public readonly int Sender, Timestamp, Sequence;
            public readonly string Name, Text;
            public Message(int sender, int timestamp, int sequence, string name, string text)
            { Sender = sender; Timestamp = timestamp; Sequence = sequence; Name = name; Text = text; }
        }

        private void Awake()
        {
            if (history != null) history.richText = false;
            if (input == null) return;
            input.characterLimit = MaxLength;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.gameObject.SetActive(false);
        }

        public override void OnEnable()
        {
            base.OnEnable();
            if (input != null) input.onSubmit.AddListener(Submit);
        }
        public override void OnDisable()
        {
            if (input != null) input.onSubmit.RemoveListener(Submit);
            if (editing) CloseInput();
            base.OnDisable();
        }
        public override void OnJoinedRoom() => ResetChat();
        public override void OnLeftRoom() => ResetChat();
        public override void OnDisconnected(DisconnectCause cause) => ResetChat();

        private void ResetChat()
        {
            messages.Clear(); lastSequence.Clear(); sequence = 0; nextSend = 0;
            if (editing) CloseInput();
            Refresh();
        }

        private void Update()
        {
            if (!PhotonNetwork.InRoom || input == null || Keyboard.current == null) return;
            if (!editing && Keyboard.current.tKey.wasPressedThisFrame)
            {
                editing = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                input.gameObject.SetActive(true);
                input.Select(); input.ActivateInputField();
            }
            else if (editing && Keyboard.current.escapeKey.wasPressedThisFrame) CloseInput();
        }

        private void CloseInput()
        {
            editing = false;
            if (input != null) { input.text = ""; input.DeactivateInputField(); input.gameObject.SetActive(false); }
            Cursor.lockState = PhotonNetwork.InRoom ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !PhotonNetwork.InRoom;
        }

        private void Submit(string value)
        {
            if (!editing) return;
            if (string.IsNullOrWhiteSpace(value) || TrySend(value)) CloseInput();
            else if (input != null)
            {
                input.Select();
                input.ActivateInputField();
            }
        }

        public bool TrySend(string text)
        {
            if (!PhotonNetwork.InRoom || string.IsNullOrWhiteSpace(text) || Time.unscaledTime < nextSend) return false;
            text = text.Trim();
            if (text.Length > MaxLength) return false;
            int next = sequence + 1;
            if (!PhotonNetwork.RaiseEvent(MessageEvent,
                new object[] { PhotonNetwork.ServerTimestamp, next, text },
                new RaiseEventOptions { Receivers = ReceiverGroup.All, CachingOption = EventCaching.DoNotCache },
                SendOptions.SendReliable)) return false;
            sequence = next;
            nextSend = Time.unscaledTime + 0.4f;
            return true;
        }

        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent.Code != MessageEvent || !PhotonNetwork.InRoom ||
                photonEvent.CustomData is not object[] data || data.Length != 3 ||
                data[0] is not int timestamp || data[1] is not int serial || serial <= 0 ||
                data[2] is not string text || string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return;
            int actor = photonEvent.Sender;
            Photon.Realtime.Player sender = PhotonNetwork.CurrentRoom.GetPlayer(actor);
            if (sender == null || (lastSequence.TryGetValue(actor, out int previous) && serial <= previous)) return;
            // Ignore grossly invalid clocks. ServerTimestamp is a synced client clock, not a signed server receipt.
            if (System.Math.Abs((long)unchecked(PhotonNetwork.ServerTimestamp - timestamp)) > 60000) return;
            lastSequence[actor] = serial;
            messages.Add(new Message(actor, timestamp, serial, string.IsNullOrWhiteSpace(sender.NickName) ? $"Player {actor}" : sender.NickName, text.Trim()));
            messages.Sort((a, b) =>
            {
                int time = unchecked(a.Timestamp - b.Timestamp);
                if (time != 0) return time;
                int id = a.Sender.CompareTo(b.Sender);
                return id != 0 ? id : a.Sequence.CompareTo(b.Sequence);
            });
            if (messages.Count > HistoryLimit) messages.RemoveAt(0);
            Refresh();
        }

        private void Refresh()
        {
            if (history == null) return;
            var builder = new System.Text.StringBuilder();
            foreach (Message message in messages)
            {
                var clock = System.TimeSpan.FromMilliseconds(unchecked((uint)message.Timestamp));
                builder.Append('[').Append(clock.ToString(@"hh\:mm\:ss")).Append("] ")
                    .Append(message.Name.Replace('\n', ' ').Replace('\r', ' ')).Append(": ")
                    .AppendLine(message.Text.Replace('\n', ' ').Replace('\r', ' '));
            }
            history.text = builder.ToString();
            if (historyScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                historyScroll.verticalNormalizedPosition = 0;
            }
        }
    }
}
