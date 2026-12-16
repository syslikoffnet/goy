using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using BattlegroundX.Player;

public enum MatchPhase { Lobby, Countdown, InProgress, Ended }

public class NetworkMatchManager : NetworkBehaviour
{
    public static NetworkMatchManager Instance { get; private set; }

    [Header("Settings")]
    [SerializeField] private float pairGraceTime    = 3f;    // two+ players in → brief grace
    [SerializeField] private float soloStartDelay   = 12f;   // nobody joined → start anyway
    [SerializeField] private float countdownTime   = 5f;
    [SerializeField] private float matchDuration   = 900f;
    [SerializeField] private float returnToLobbyDelay = 10f;
    [SerializeField] private int   minPlayersToStart  = 2;

    private bool _forceStart;

    [Header("Bots")]
    [SerializeField] private int targetTotalPlayers = 6;

    private int _participantCount;
    private readonly List<NetworkObject> _bots = new();

    public int BotCount => _bots.Count;

    
    public NetworkVariable<MatchPhase> Phase = new(MatchPhase.Lobby,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<float> TimeRemaining = new(900f,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<int>   AliveCount = new(0,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<ulong> WinnerClientId = new(ulong.MaxValue,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public NetworkVariable<bool>  MatchEnded = new(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    
    private readonly List<ulong> _eliminationOrder = new();
    private int _placementCounter = 0;

    
    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        Phase.Value         = MatchPhase.Lobby;
        TimeRemaining.Value = matchDuration;
        MatchEnded.Value    = false;
        WinnerClientId.Value = ulong.MaxValue;

        NetworkManager.Singleton.OnClientConnectedCallback    += OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback   += OnClientDisconnect;

        StartCoroutine(LobbyLoop());
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback  -= OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnect;
        }
    }

    
    private IEnumerator LobbyLoop()
    {
        _forceStart = false;
        float waited = 0f;
        while (Phase.Value == MatchPhase.Lobby)
        {
            waited += Time.deltaTime;
            int connected = NetworkManager.Singleton.ConnectedClientsList.Count;
            // Two+ players are in → short grace, then go.
            if (connected >= minPlayersToStart && waited >= pairGraceTime) break;
            // Nobody joined → start a solo match anyway; the game must be playable alone.
            if (waited >= soloStartDelay) break;
            // Everyone currently connected pressed READY (or host forced it).
            if (_forceStart) break;
            yield return null;
        }
        StartCoroutine(CountdownLoop());
    }

    public void RequestForceStart()
    {
        if (IsServer) _forceStart = true;
    }

    private IEnumerator CountdownLoop()
    {
        Phase.Value = MatchPhase.Countdown;
        float t = countdownTime;
        while (t > 0f)
        {
            t -= Time.deltaTime;
            TimeRemaining.Value = t;
            yield return null;
        }
        StartMatch();
    }

    private void StartMatch()
    {
        Phase.Value         = MatchPhase.InProgress;
        TimeRemaining.Value = matchDuration;
        MatchEnded.Value    = false;
        _eliminationOrder.Clear();
        _placementCounter = NetworkManager.Singleton.ConnectedClientsList.Count;
        SpawnManager.Instance?.ResetSpawnPoints();

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
            SpawnManager.Instance?.TeleportToSpawn(client.ClientId);

        SpawnBots();
        _participantCount = NetworkManager.Singleton.ConnectedClientsList.Count + _bots.Count;

        UpdateAliveCount();
    }

    private void SpawnBots()
    {
        if (_bots.Count > 0) return;
        var nm = NetworkManager.Singleton;
        var prefab = nm.NetworkConfig != null ? nm.NetworkConfig.PlayerPrefab : null;
        if (prefab == null) return;

        int want = Mathf.Max(0, targetTotalPlayers - nm.ConnectedClientsList.Count);
        for (int i = 0; i < want; i++)
        {
            var go = Instantiate(prefab);
            go.name = "Bot_" + (i + 1);

            var cc = go.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            var spawnMgr = SpawnManager.Instance;
            if (spawnMgr != null) go.transform.position = spawnMgr.ReserveSpawnPosition();

            go.AddComponent<BotController>();

            // Red team uniform: recolour every model surface (instance
            // materials — the host's own blue stays untouched). Weapons keep
            // their own dark look.
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                string n = r.gameObject.name;
                if (n.Contains("M4") || n.Contains("Weapon")) continue;
                r.material.color = new Color(0.85f, 0.24f, 0.18f);
            }

            var no = go.GetComponent<NetworkObject>();
            if (no == null) { Destroy(go); continue; }
            no.SpawnWithOwnership(NetworkManager.ServerClientId);
            if (cc != null) cc.enabled = true;
            _bots.Add(no);
        }
    }

    
    private void Update()
    {
        if (!IsServer || Phase.Value != MatchPhase.InProgress) return;

        TimeRemaining.Value = Mathf.Max(0f, TimeRemaining.Value - Time.deltaTime);
        UpdateAliveCount();

        // Don't decide the match while someone's player object is still spawning.
        foreach (var c in NetworkManager.Singleton.ConnectedClientsList)
            if (c.PlayerObject == null) return;

        if (AliveCount.Value == 0 || (AliveCount.Value <= 1 && _participantCount > 1))
            EndMatch(GetLastAliveId());
        else if (TimeRemaining.Value <= 0f)
            EndMatch(GetLastAliveId());
    }

    private void UpdateAliveCount()
    {
        int count = 0;
        foreach (var hp in FindObjectsOfType<NetworkHealth>())
            if (hp.IsAlive) count++;
        AliveCount.Value = count;
    }

    private ulong GetLastAliveId()
    {
        foreach (var hp in FindObjectsOfType<NetworkHealth>())
        {
            if (!hp.IsAlive) continue;
            if (BotController.IsBot(hp.gameObject))
                return BotController.DisplayId(hp.NetworkObject);
            return hp.OwnerClientId;
        }
        return ulong.MaxValue;
    }

    
    public void RegisterEliminationOnServer(ulong eliminatedId, ulong killerId)
    {
        if (!IsServer) return;
        if (_eliminationOrder.Contains(eliminatedId)) return;

        _eliminationOrder.Add(eliminatedId);
        int place = _placementCounter--;

        
        if (NetworkManager.Singleton.ConnectedClients.TryGetValue(eliminatedId, out var client))
            client.PlayerObject?.GetComponent<PlayerStats>()?.SetPlacementOnServer(place);

        UpdateAliveCount();
        EliminationClientRpc(eliminatedId, killerId, place);
    }

    [ClientRpc]
    private void EliminationClientRpc(ulong eliminatedId, ulong killerId, int placement)
    {
        NetworkHUD.Instance?.ShowElimination(eliminatedId, killerId, placement);
    }

    
    private void EndMatch(ulong winnerId)
    {
        if (MatchEnded.Value) return;

        WinnerClientId.Value = winnerId;
        MatchEnded.Value     = true;
        Phase.Value          = MatchPhase.Ended;

        
        if (winnerId != ulong.MaxValue &&
            NetworkManager.Singleton.ConnectedClients.TryGetValue(winnerId, out var winner))
            winner.PlayerObject?.GetComponent<PlayerStats>()?.SetPlacementOnServer(1);

        StartCoroutine(ReturnToLobby());
    }

    private IEnumerator ReturnToLobby()
    {
        yield return new WaitForSeconds(returnToLobbyDelay);

        foreach (var no in _bots)
            if (no != null && no.IsSpawned) no.Despawn();
        _bots.Clear();

        Phase.Value         = MatchPhase.Lobby;
        MatchEnded.Value    = false;
        WinnerClientId.Value = ulong.MaxValue;
        TimeRemaining.Value  = matchDuration;
        _eliminationOrder.Clear();
        _placementCounter = 0;

        
        foreach (var c in NetworkManager.Singleton.ConnectedClientsList)
        {
            var hp = c.PlayerObject?.GetComponent<NetworkHealth>();
            hp?.RespawnOnServer();
            SpawnManager.Instance?.TeleportToSpawn(c.ClientId);
        }

        ReturnToLobbyClientRpc();
        StartCoroutine(LobbyLoop());
    }

    [ClientRpc]
    private void ReturnToLobbyClientRpc()
    {
        NetworkHUD.Instance?.ShowLobbyScreen();
    }

    
    private void OnClientConnected(ulong id)
    {
        UpdateAliveCount();
        // Drop-in joiners enter a running match: put them on a spawn point
        // as soon as their player object exists.
        if (Phase.Value == MatchPhase.Countdown || Phase.Value == MatchPhase.InProgress)
            StartCoroutine(TeleportWhenSpawned(id));
    }

    private void OnClientDisconnect(ulong id)   => UpdateAliveCount();

    private IEnumerator TeleportWhenSpawned(ulong id)
    {
        for (int i = 0; i < 30; i++)
        {
            yield return null;
            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.ConnectedClients.TryGetValue(id, out var client) &&
                client.PlayerObject != null)
            {
                SpawnManager.Instance?.TeleportToSpawn(id);
                yield break;
            }
        }
    }
}