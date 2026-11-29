using System;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace Shooter.Networking
{
    internal interface IShooterNetworkProvider
    {
        event Action ConnectedToMaster;
        event Action JoinedRoom;
        event Action<short, string> JoinFailed;
        event Action<short, string> CreateFailed;
        event Action LeftRoom;
        event Action<DisconnectCause> Disconnected;

        ClientState State { get; }

        bool Connect(AppSettings settings);
        bool JoinOrCreate(string room, RoomOptions options);
        bool Rejoin(string room);
        bool Leave(bool reserve);
        void Disconnect();
    }

    [DisallowMultipleComponent]
    public sealed class PhotonShooterNetworkProvider : MonoBehaviourPunCallbacks, IShooterNetworkProvider
    {
        public event Action ConnectedToMaster;
        public event Action JoinedRoom;
        public event Action<short, string> JoinFailed;
        public event Action<short, string> CreateFailed;
        public event Action LeftRoom;
        public event Action<DisconnectCause> Disconnected;

        public ClientState State => PhotonNetwork.NetworkClientState;

        public bool Connect(AppSettings settings)
        {
            return PhotonNetwork.ConnectUsingSettings(settings);
        }

        public bool JoinOrCreate(string room, RoomOptions options)
        {
            return PhotonNetwork.JoinOrCreateRoom(room, options, TypedLobby.Default);
        }

        public bool Rejoin(string room)
        {
            return PhotonNetwork.RejoinRoom(room);
        }

        public bool Leave(bool reserve)
        {
            return PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null && PhotonNetwork.NetworkingClient.Server == ServerConnection.GameServer && PhotonNetwork.LeaveRoom(reserve);
        }

        public void Disconnect()
        {
            PhotonNetwork.Disconnect();
        }

        public override void OnConnectedToMaster()
        {
            ConnectedToMaster?.Invoke();
        }

        public override void OnJoinedRoom()
        {
            JoinedRoom?.Invoke();
        }

        public override void OnJoinRoomFailed(short code, string message)
        {
            JoinFailed?.Invoke(code, message);
        }

        public override void OnCreateRoomFailed(short code, string message)
        {
            CreateFailed?.Invoke(code, message);
        }

        public override void OnLeftRoom()
        {
            LeftRoom?.Invoke();
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            Disconnected?.Invoke(cause);
        }
    }
}
