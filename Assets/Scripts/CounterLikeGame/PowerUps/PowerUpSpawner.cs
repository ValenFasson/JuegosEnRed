using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shooter.Rounds;
using Shooter.Flow;
using Photon.Realtime;

[DisallowMultipleComponent]
[RequireComponent(typeof(PhotonView))]
public class PowerUpSpawner : MonoBehaviourPunCallbacks
{
    public const string ScenePath = "Assets/ArchivosNuevosValen/Scenes/GameFlowScenes/FPS1.unity";
    public const string SecondScenePath = "Assets/ArchivosNuevosValen/Scenes/GameFlowScenes/FPS2.unity";
    public const string ThirdScenePath = "Assets/ArchivosNuevosValen/Scenes/GameFlowScenes/FPS3.unity";

    public static bool IsFPSScene(Scene scene) =>
        scene.IsValid() && scene.path is ScenePath or SecondScenePath or ThirdScenePath;

    [SerializeField] private Transform[] spawnPoints;
    [SerializeField] private PowerUpPickup[] prefabs;
    [SerializeField, Min(0)] private int weaponCount = 8;
    [SerializeField, Min(0)] private int powerUpCount = 2;

    private PowerUpPickup[] instances;
    private bool spawningEnabled;
    private float nextSpawnCheck;
    private bool roundActive = true;
    private bool cleaned;

    public int PointCount => spawnPoints != null ? spawnPoints.Length : 0;
    public IReadOnlyList<PowerUpPickup> Pickups => instances;
    private string ResetKey => $"pickups.reset.{RoundCombatContext.MatchIndex}.{photonView.ViewID}";
    private string ActiveKey => $"pickups.active.{RoundCombatContext.MatchIndex}.{photonView.ViewID}";
    private bool IsPlaying => IsFPSScene(gameObject.scene) && roundActive &&
        (!PhotonNetwork.InRoom || (RoundCombatContext.Enabled && RoundCombatContext.Phase == RoundPhase.Playing &&
            (ShooterSceneFlow.Active == null || ShooterSceneFlow.Active.CanRunRounds)));
    private bool CanSpawn => !PhotonNetwork.InRoom || (RoundCombatContext.Enabled &&
        (RoundCombatContext.Phase == RoundPhase.Countdown || RoundCombatContext.Phase == RoundPhase.Playing) &&
        (ShooterSceneFlow.Active == null || ShooterSceneFlow.Active.CanRunRounds));

    // Punto de entrada para el futuro manager de rondas; el Master comparte la fase.
    public void SetRoundActive(bool active)
    {
        if (!IsFPSScene(gameObject.scene)) return;
        if (PhotonNetwork.InRoom)
        {
            if (!PhotonNetwork.IsMasterClient)
                return;
            if (!RoundCombatContext.WriteState(new ExitGames.Client.Photon.Hashtable { { ActiveKey, active } })) return;
        }
        roundActive = active;
        spawningEnabled = IsPlaying;
        if (instances != null)
            foreach (PowerUpPickup pickup in instances)
                if (pickup != null) pickup.SetSpawningEnabled(spawningEnabled);
    }

    private System.Collections.IEnumerator Start()
    {
        ReadActivity();
        // Preparar los modelos en distintos frames durante la carga, en cada cliente.
        if (prefabs == null) yield break;
        foreach (PowerUpPickup prefab in prefabs)
        {
            if (prefab == null || !prefab.IsWeapon) continue;
            WeaponPickup.Prewarm(prefab.Gun);
            yield return null;
        }
    }

    public override void OnRoomPropertiesUpdate(ExitGames.Client.Photon.Hashtable changed)
    {
        if (changed.ContainsKey(ActiveKey)) ReadActivity();
    }

    public override void OnMasterClientSwitched(Player master) => ReadActivity();

    private void ReadActivity()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(ActiveKey, out object data) && data is bool active)
            roundActive = active;
    }

    public void ResetForRound()
    {
        if (!IsFPSScene(gameObject.scene)) return;
        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
            return;
        if (instances == null) return;
        bool reset = true;
        foreach (PowerUpPickup pickup in instances)
        {
            if (pickup != null)
                reset &= pickup.ResetPickupForRound();
            else reset = false;
        }
        if (reset && PhotonNetwork.InRoom)
            RoundCombatContext.WriteState(new ExitGames.Client.Photon.Hashtable { { ResetKey, RoundCombatContext.Number } });
    }

    private void Awake()
    {
        if (!IsFPSScene(gameObject.scene))
        {
            instances = new PowerUpPickup[0];
            enabled = false;
            return;
        }
        int count = Mathf.Max(0, weaponCount) + Mathf.Max(0, powerUpCount);
        instances = new PowerUpPickup[Mathf.Min(count, PointCount)];
    }

    private void Update()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient && ShooterSceneFlow.Active != null &&
            ShooterSceneFlow.Active.Phase == MatchFlowPhase.Cleanup)
        {
            CleanupMatch();
            return;
        }
        bool playing = IsPlaying;
        if (playing != spawningEnabled)
        {
            spawningEnabled = playing;
            foreach (PowerUpPickup pickup in instances)
            {
                if (pickup != null)
                    pickup.SetSpawningEnabled(playing);
            }
        }

        if (!CanSpawn || (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient) ||
            Time.unscaledTime < nextSpawnCheck)
        {
            return;
        }

        nextSpawnCheck = Time.unscaledTime + 1f;
        if (prefabs == null || prefabs.Length == 0)
            return;

        for (int slot = 0; slot < instances.Length; slot++)
        {
            if (instances[slot] != null)
                continue;

            int point = ChooseNextPoint(null);
            int prefabIndex = ChoosePrefabIndex(slot < Mathf.Max(0, weaponCount), -1, null);
            PowerUpPickup prefab = GetPrefab(prefabIndex);
            if (point < 0 || prefab == null)
                continue;

            GameObject spawned;
            if (PhotonNetwork.InRoom)
            {
                spawned = PhotonNetwork.InstantiateRoomObject("PowerUps/" + prefab.name,
                    spawnPoints[point].position, Quaternion.identity,
                    data: new object[] { photonView.ViewID, slot, point });
            }
            else
            {
                spawned = Instantiate(prefab.gameObject, spawnPoints[point].position, Quaternion.identity);
            }

            if (spawned != null)
                spawned.GetComponent<PowerUpPickup>().BindSpawner(this, slot, point);
        }

        if (PhotonNetwork.InRoom && (!PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(ResetKey, out object data) ||
            !(data is int number) || number != RoundCombatContext.Number))
        {
            ClearDroppedWeapons();
            ResetForRound();
        }
    }

    private void ClearDroppedWeapons()
    {
        foreach (WeaponPickup pickup in FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None))
            if (pickup.gameObject.scene == gameObject.scene) pickup.Remove();
    }

    private void CleanupMatch()
    {
        if (cleaned) return;
        cleaned = true;
        ClearDroppedWeapons();
        foreach (PowerUpPickup pickup in instances)
            if (pickup != null) PhotonNetwork.Destroy(pickup.gameObject);
        var changes = new ExitGames.Client.Photon.Hashtable();
        string match = RoundCombatContext.MatchIndex.ToString();
        foreach (object key in PhotonNetwork.CurrentRoom.CustomProperties.Keys)
        {
            if (!(key is string name)) continue;
            if (name.StartsWith("powerups.player." + match + ".") || name.StartsWith("powerups.pickup." + match + ".") ||
                name.StartsWith("inventory." + match + ".") || name.StartsWith("weapon." + match + ".") ||
                name.StartsWith("pickups.reset." + match + ".") || name.StartsWith("pickups.active." + match + ".")) changes[name] = null;
        }
        if (changes.Count > 0) PhotonNetwork.CurrentRoom.SetCustomProperties(changes);
    }

    public void Register(PowerUpPickup pickup, int slot)
    {
        if (slot < 0 || slot >= instances.Length)
            return;

        instances[slot] = pickup;
        pickup.SetSpawningEnabled(IsPlaying);
    }

    public PowerUpPickup GetPrefab(int index)
    {
        return prefabs != null && index >= 0 && index < prefabs.Length ? prefabs[index] : null;
    }

    public int FindPrefabIndex(PowerUpPickup pickup)
    {
        if (prefabs == null) return -1;
        for (int i = 0; i < prefabs.Length; i++)
        {
            PowerUpPickup prefab = prefabs[i];
            if (prefab != null && prefab.Gun == pickup.Gun &&
                (prefab.IsWeapon || prefab.Type == pickup.Type)) return i;
        }
        return -1;
    }

    public int ChooseNextPrefab(PowerUpPickup pickup)
    {
        return ChoosePrefabIndex(pickup.IsWeapon, pickup.PrefabIndex, pickup);
    }

    private int ChoosePrefabIndex(bool weaponSlot, int current, PowerUpPickup moving)
    {
        if (prefabs == null) return -1;
        List<int> category = new List<int>();
        List<int> occupied = new List<int>();
        for (int i = 0; i < prefabs.Length; i++)
            if (prefabs[i] != null && prefabs[i].IsWeapon == weaponSlot) category.Add(i);
        foreach (PowerUpPickup pickup in instances)
            if (pickup != null && pickup != moving) occupied.Add(pickup.ReservedPrefabIndex);
        int[] candidates = PowerUpSpawnRules.GetPrefabCandidates(category, current, occupied);
        return candidates.Length > 0 ? candidates[Random.Range(0, candidates.Length)] : -1;
    }

    public int ChooseNextPoint(PowerUpPickup movingPickup)
    {
        List<int> occupied = new List<int>();
        foreach (PowerUpPickup pickup in instances)
        {
            if (pickup != null && pickup != movingPickup)
                occupied.Add(pickup.SpawnPointIndex);
        }

        // También descartar referencias borradas en el Inspector.
        for (int i = 0; i < PointCount; i++)
        {
            if (spawnPoints[i] == null)
                occupied.Add(i);
        }

        int current = movingPickup != null ? movingPickup.SpawnPointIndex : -1;
        int[] available = PowerUpSpawnRules.GetFreePoints(PointCount, current, occupied);
        return available.Length > 0 ? available[Random.Range(0, available.Length)] : -1;
    }

    public Vector3 GetSpawnPosition(int index)
    {
        return spawnPoints[index].position;
    }

    private void OnDrawGizmosSelected()
    {
        if (spawnPoints == null)
            return;

        Gizmos.color = Color.cyan;
        foreach (Transform point in spawnPoints)
        {
            if (point != null)
                Gizmos.DrawWireSphere(point.position, 0.4f);
        }
    }
}
