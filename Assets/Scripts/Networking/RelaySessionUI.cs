using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class RelaySessionUI : MonoBehaviour
{
    public static RelaySessionUI Instance { get; private set; }

    [Header("Input / Output")]
    [SerializeField] private TMP_InputField joinCodeInput;
    [SerializeField] private TMP_Text       joinCodeText;
    [SerializeField] private TMP_Text       statusText;
    [SerializeField] private TMP_Text       playerListText;

    [Header("Panels")]
    [SerializeField] private GameObject lobbyPanel;
    [SerializeField] private GameObject countdownPanel;
    [SerializeField] private TMP_Text   countdownText;

    [Header("Config")]
    [SerializeField, Min(1)] private int maxConnections = 15;

    private bool _servicesReady;

    
    private void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
    }

    private async void Start()
    {
        BindSceneButtons();
        await InitializeServices();
        StartCoroutine(PlayerListRefresh());
    }

    // Button listeners added while the scene is GENERATED are not serialized
    // into the .unity file — re-bind them here on device, otherwise the
    // connection panel is dead (taps register, nothing happens).
    private void BindSceneButtons()
    {
        BindButton("HostButton",   HostGame);
        BindButton("VsBotsButton", HostGameWithBots);
        BindButton("JoinButton",   JoinGame);
        BindButton("LeaveButton",  LeaveGame);
    }

    private static void BindButton(string name, UnityEngine.Events.UnityAction handler)
    {
        var go = GameObject.Find(name);
        var btn = go != null ? go.GetComponent<Button>() : null;
        if (btn != null) btn.onClick.AddListener(handler);
    }

    
    private async Task InitializeServices()
    {
        try
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            _servicesReady = true;
            SetStatus("Ready — Host a match or enter a join code.");
        }
        catch (Exception e)
        {
            // Not linked to a Unity Cloud project yet — keep the UI calm and
            // leave full details in the log; Host/Join re-tries on click.
            SetStatus("Multiplayer services aren't linked yet (Host/Join disabled).");
            Debug.LogException(e);
        }
    }

    
    public async void HostGame() => await HostGameImpl(false);

    // Host and skip the lobby wait — bots fill the match immediately.
    public async void HostGameWithBots() => await HostGameImpl(true);

    private async Task HostGameImpl(bool withBots)
    {
        if (_opBusy) return;
        _opBusy = true;
        try
        {
            // Services are best-effort for hosting: if Relay is unreachable we
            // fall back to a local listen server so VS BOTS always works.
            if (!await EnsureReady(requireServices: false)) return;

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            string code = null;
            try
            {
                SetStatus("Creating Relay allocation…");
                Allocation alloc = await RelayService.Instance.CreateAllocationAsync(maxConnections);
                code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
                transport.SetRelayServerData(new RelayServerData(alloc, "dtls"));
            }
            catch (Exception e)
            {
                // Offline fallback: direct local host (no internet / relay down).
                Debug.LogException(e);
                code = null;
                transport.SetRelayServerData(default);
                transport.SetConnectionData("127.0.0.1", 7777);
                SetStatus("Relay unavailable — starting OFFLINE host…");
            }

            if (NetworkManager.Singleton.StartHost())
            {
                _lastJoinCode = code;
                if (joinCodeText != null)
                    joinCodeText.text = code != null ? "JOIN CODE: " + code : "JOIN CODE: offline";
                if (withBots)
                {
                    SetStatus(code != null ? "Hosting — bots incoming!"
                                           : "Offline host — bots incoming!");
                    NetworkMatchManager.Instance?.RequestForceStart();
                }
                else SetStatus(code != null
                    ? "Hosting. Share the join code above."
                    : "Offline host started (bots will fill in).");
            }
            else SetStatus("NetworkManager could not start host.");
        }
        catch (Exception e)
        {
            SetStatus("Host failed: " + e.Message);
            Debug.LogException(e);
        }
        finally { _opBusy = false; }
    }

    
    public async void JoinGame()
    {
        if (_opBusy) return;
        _opBusy = true;
        try { await JoinGameImpl(); }
        finally { _opBusy = false; }
    }

    private async Task JoinGameImpl()
    {
        if (!await EnsureReady(requireServices: true)) return;
        string code = joinCodeInput != null ? joinCodeInput.text.Trim().ToUpperInvariant() : "";
        if (string.IsNullOrWhiteSpace(code)) { SetStatus("Enter a join code."); return; }
        try
        {
            SetStatus("Joining Relay…");
            JoinAllocation alloc = await RelayService.Instance.JoinAllocationAsync(code);
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(new RelayServerData(alloc, "dtls"));

            if (NetworkManager.Singleton.StartClient()) { _wasConnecting = true; SetStatus("Connecting to host…"); }
            else SetStatus("NetworkManager could not start client.");
        }
        catch (Exception e)
        {
            SetStatus("Join failed: " + e.Message);
            Debug.LogException(e);
        }
    }

    
    public void LeaveGame()
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();
        if (joinCodeText != null) joinCodeText.text = "";
        _lastJoinCode = null;
        _wasInSession = false;
        if (lobbyPanel != null) lobbyPanel.SetActive(true);
        HideCountdown();
        SetStatus("Disconnected.");
    }

    
    public void ShowCountdown(float seconds)
    {
        _countdownShown = true;
        if (lobbyPanel != null)      lobbyPanel.SetActive(false);
        if (countdownPanel != null)  countdownPanel.SetActive(true);
        if (countdownText != null)   countdownText.text = Mathf.CeilToInt(seconds).ToString();
    }

    public void HideCountdown()
    {
        _countdownShown = false;
        if (countdownPanel != null)  countdownPanel.SetActive(false);
    }

    // Called by NetworkHUD on every match phase transition.
    public void OnPhaseChanged(MatchPhase phase, float timeRemaining)
    {
        string code = string.IsNullOrEmpty(_lastJoinCode) ? "" : $"  Your code: {_lastJoinCode}";
        switch (phase)
        {
            case MatchPhase.Lobby:
                if (lobbyPanel != null) lobbyPanel.SetActive(true);
                HideCountdown();
                SetStatus("Lobby — match starts automatically in a few seconds." + code);
                break;
            case MatchPhase.Countdown:
                ShowCountdown(timeRemaining);
                SetStatus($"Match starting in {Mathf.CeilToInt(timeRemaining)}…");
                break;
            case MatchPhase.InProgress:
                if (lobbyPanel != null) lobbyPanel.SetActive(false);
                HideCountdown();
                SetStatus("FIGHT! Eliminate everyone." + code);
                break;
            case MatchPhase.Ended:
                HideCountdown();
                SetStatus("Match over.");
                break;
        }
    }

    
    private IEnumerator PlayerListRefresh()
    {
        while (true)
        {
            yield return new WaitForSeconds(2f);
            if (playerListText == null) continue;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening)
            {
                playerListText.text = "";
                continue;
            }
            var sb = new System.Text.StringBuilder("Players online:\n");
            int i = 1;
            foreach (var id in nm.ConnectedClientsIds)
                sb.AppendLine($"  {i++}. Client {id}{(id == nm.LocalClientId ? " (you)" : "")}");
            playerListText.text = sb.ToString();
        }
    }

    
    private async Task<bool> EnsureReady(bool requireServices)
    {
        if (!_servicesReady) await InitializeServices();
        if (requireServices && !_servicesReady) return false;
        if (NetworkManager.Singleton == null)
        { SetStatus("Add NetworkManager + UnityTransport to the scene."); return false; }
        if (NetworkManager.Singleton.IsListening)
        { SetStatus("Already in a session. Leave first."); return false; }
        return true;
    }

    private string _baseStatus = "";
    private int    _tapCount;
    private bool   _opBusy;
    private string _lastHit = "-";
    private string _lastJoinCode;
    private bool   _wasConnecting;
    private bool   _wasInSession;
    private bool   _countdownShown;

    private void SetStatus(string msg)
    {
        Debug.Log("[Relay] " + msg);
        _baseStatus = msg;
        RefreshStatus();
    }

    // Live on-device input diagnostics: raw tap counter + EventSystem presence,
    // so a dead UI on device is immediately distinguishable from a dead handler.
    private void RefreshStatus()
    {
        if (statusText == null) return;
        string es = UnityEngine.EventSystems.EventSystem.current != null ? "on" : "OFF";
        statusText.text = _baseStatus + "  [taps:" + _tapCount + " ES:" + es +
                          " hit:" + _lastHit + "]";
    }

    private void Update()
    {
        var nm = NetworkManager.Singleton;

        // Session ended remotely (host left / connection lost) → bring the panel back.
        if (_wasInSession && (nm == null || !nm.IsClient))
        {
            _wasInSession = false;
            _lastJoinCode = null;
            if (lobbyPanel != null) lobbyPanel.SetActive(true);
            HideCountdown();
            SetStatus("Disconnected — the match session ended.");
        }
        else if (nm != null && nm.IsClient)
        {
            _wasInSession = true;
        }

        // Join handshake finished.
        if (_wasConnecting && nm != null && nm.IsConnectedClient)
        {
            _wasConnecting = false;
            SetStatus("Connected — waiting for the match to start…");
        }

        // Live countdown numbers.
        if (_countdownShown && countdownText != null)
        {
            var m = NetworkMatchManager.Instance;
            if (m != null) countdownText.text = Mathf.CeilToInt(m.TimeRemaining.Value).ToString();
        }

        if (!_servicesReady || _baseStatus == "") return;
        bool newTap = false;
        for (int i = 0; i < Input.touchCount; i++)
            if (Input.GetTouch(i).phase == TouchPhase.Began) { _tapCount++; newTap = true; }
        if (Input.GetMouseButtonDown(0)) { _tapCount++; newTap = true; }
        if (newTap)
        {
            // Which UI graphic is on top under this tap? Shows instantly in the
            // status line whether a button is hit or something eats the raycast.
            var es = EventSystem.current;
            if (es != null)
            {
                var ped = new PointerEventData(es) { position = Input.mousePosition };
                var results = new List<RaycastResult>();
                es.RaycastAll(ped, results);
                _lastHit = results.Count > 0 ? results[0].gameObject.name : "none";
            }
            RefreshStatus();
        }
    }
}