// Port: tela "Online" do CLS (abre pelo botão Online do menu de pausa). Duas vistas:
//   - Salas: nome do jogador, região, lista de salas públicas (da região escolhida ou de todas), criar sala
//     pública/privada e entrar com código.
//   - Sala: código para compartilhar, jogadores (anfitrião, pronto), fase escolhida, pronto/começar, sair.
// A rede fica no OnlineClient; aqui é só interface (montada por código com o PortUi).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static PortUi;

public class OnlineScreen : MonoBehaviour
{
    // continentes do Cloudflare usados como regiões das salas ("" = automático)
    private static readonly (string code, string label)[] Regions =
    {
        ("", "Automática"),
        ("SA", "América do Sul"),
        ("NA", "América do Norte"),
        ("EU", "Europa"),
        ("AS", "Ásia"),
        ("OC", "Oceania"),
        ("AF", "África"),
    };

    public static OnlineScreen instance { get; private set; }

    public static bool IsOpen => instance != null && instance.panel != null && instance.panel.activeSelf;

    public static string MenuLabel => "Online";

    /// <summary>Abrir a tela assim que o CLS carregar.</summary>
    public static bool openOnArrival;

    private OnlineClient client => OnlineClient.Instance;

    private GameObject panel;
    private Text titleText;
    private Text pingText;
    private Text toastText;
    private GameObject toast;
    private float toastUntil;

    // vista "Salas"
    private GameObject lobbyView;
    private InputField nameField;
    private Button regionButton;
    private Button allRegionsButton;
    private RectTransform roomList;
    private Text roomListStatus;
    private InputField codeField;
    private bool showAllRegions = true; // padrão: salas de todas as regiões
    private bool busy;
    private GameObject regionMenu;
    private RectTransform regionMenuList;

    // vista "Sala"
    private GameObject roomView;
    private Text roomCodeText;
    private Text roomInfoText;
    private RectTransform playerList;
    private Text levelText;
    private Button chooseLevelButton;
    private Button optionsButton;
    private GameObject optionsView;
    private Button languageButton;
    private Button updatesButton;
    private Button resetServersButton;
    private InputField primaryField;
    private InputField fallbackField;
    private Selectable focus; // item marcado pela navegação por teclado
    private Button immortalButton;
    private Button speedButton;
    private Text modsText;
    private InputField passwordField;
    private int banArmedId = -1;
    private float banArmedUntil;
    private Button filterButton;
    private Button suggestLevelButton;
    private Button suggestionsButton;
    private GameObject suggestView;
    private RectTransform suggestList;
    private Text suggestHint;
    private Button suggestAddButton;
    private string suggestSignature;
    private bool pickingForSuggest;
    private Button joinSoundButton;
    private Button ghostOpacityButton;
    private Button ghostNamesButton;
    private Button hideLevelNameButton;
    private Button hideHitTextButton;
    private Text statsText;
    private int reportArmedId = -1;
    private float reportArmedUntil;
    private Button queueAddButton;
    private Button queueClearButton;
    private Text queueText;
    private Text levelPickerTitle;
    private bool pickingForQueue;
    private static readonly float[] SpeedSteps = { 1f, 1.25f, 1.5f, 1.75f, 2f, 0.5f, 0.75f };
    private Button readyButton;
    private Button startButton;

    // ------------------------------------------------------------------ entrada

    public static void AttachToCLS()
    {
        if (instance != null)
        {
            return;
        }
        var go = new GameObject("OnlineScreen");
        instance = go.AddComponent<OnlineScreen>();
        OnlineOptions.ApplyLanguage(); // idioma escolhido nas opções
        instance.Build();
        if (openOnArrival)
        {
            openOnArrival = false;
            Open();
        }
        else if (OnlineClient.Exists && OnlineClient.Instance.state == OnlineClient.State.InRoom)
        {
            // voltou de uma partida: reabre a sala
            OnlineMatch.Instance.Recheck();
            Open();
        }
    }

    public static void Open()
    {
        if (instance != null)
        {
            instance.StartCoroutine(instance.OpenNextFrame());
        }
    }

    public static void Close()
    {
        if (instance != null)
        {
            instance.SetOpen(false);
        }
    }

    private RawImage blurBackground;
    private TakeScreenshot screenshot;

    private static bool TransitionVisible()
    {
        var ui = scrUIController.instance;
        return ui != null && (ui.isWipingToBlack || (ui.transitionPanel != null && ui.transitionPanel.gameObject.activeInHierarchy));
    }

    private IEnumerator OpenNextFrame()
    {
        yield return null; // o menu de pausa ainda está fechando
        // logo depois de carregar o CLS (portal do menu principal) a transição de tela ainda está preta:
        // espera ela sumir, senão a foto do fundo sai preta (no máximo 3 s)
        float waitUntil = Time.unscaledTime + 3f;
        while (Time.unscaledTime < waitUntil && TransitionVisible())
        {
            yield return null;
        }
        // o mesmo fundo do menu de pausa: foto da tela desfocada (tirada antes da tela aparecer) e escurecida
        try
        {
            screenshot ??= new TakeScreenshot();
        }
        catch
        {
            screenshot = null;
        }
        if (screenshot != null && blurBackground != null)
        {
            yield return screenshot.GetBlurredScreenshot(blurBackground);
            if (blurBackground.texture != null)
            {
                blurBackground.color = new Color(0.4528302f, 0.4528302f, 0.4528302f, 1f);
            }
        }
        SetOpen(true);
    }

    private void OnEnable()
    {
        var c = client;
        c.OnRoomChanged += RefreshRoom;
        c.OnError += ShowToast;
        c.OnLeft += OnLeftRoom;
        c.OnChatLine += AppendChat;
        OnlineMatch.Instance.OnLevelStateChanged += RefreshRoom;
    }

    private void OnDisable()
    {
        if (!OnlineClient.Exists)
        {
            return;
        }
        var c = client;
        c.OnRoomChanged -= RefreshRoom;
        c.OnError -= ShowToast;
        c.OnLeft -= OnLeftRoom;
        c.OnChatLine -= AppendChat;
        OnlineMatch.Instance.OnLevelStateChanged -= RefreshRoom;
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    private void SetOpen(bool open)
    {
        if (open == IsOpen)
        {
            return;
        }
        panel.SetActive(open);
        if (ADOBase.playerManager != null)
        {
            ADOBase.playerManager.SetAllPlayerResponsive(!open);
        }
        if (open)
        {
            if (scnCLS.instance != null)
            {
                scnCLS.instance.optionsPanels.HideAnyPanel();
            }
            ShowView(client.state == OnlineClient.State.InRoom);
            if (client.state != OnlineClient.State.InRoom)
            {
                StartCoroutine(Connect());
            }
        }
    }

    private void Update()
    {
        if (!IsOpen)
        {
            return;
        }
        if (toast.activeSelf && Time.unscaledTime > toastUntil)
        {
            toast.SetActive(false);
        }
        AutoRefreshRooms();
        HandleKeyboard();
        float ping = client.pingMs;
        string p = client.state == OnlineClient.State.InRoom && ping >= 0f ? $"{ping:0} ms" : "";
        if (pingText.text != p)
        {
            SetText(pingText, p);
            pingText.color = ping < 80f ? new Color(0.55f, 0.9f, 0.6f) : ping < 160f ? new Color(1f, 0.85f, 0.4f) : Danger;
        }
    }

    // ------------------------------------------------------------------ fluxo

    private IEnumerator Connect()
    {
        if (!OnlineClient.ServerConfigured)
        {
            SetListStatus("O servidor online ainda não foi configurado neste jogo.");
            yield break;
        }
        SetListStatus("Conectando…");
        string error = null;
        yield return client.FetchInfo(e => error = e);
        if (error != null)
        {
            SetListStatus("Sem conexão com o servidor online.\n" + error);
            yield break;
        }
        UpdateRegionLabels();
        yield return RefreshRooms();
    }

    private const float AutoRefreshSeconds = 5f;
    private float nextAutoRefresh;

    // a lista de salas se atualiza sozinha enquanto a tela de salas está aberta
    private void AutoRefreshRooms()
    {
        if (busy || !lobbyView.activeSelf || regionMenu.activeSelf || !OnlineClient.ServerConfigured ||
            client.state != OnlineClient.State.Offline || Time.unscaledTime < nextAutoRefresh)
        {
            return;
        }
        StartCoroutine(RefreshRooms(silent: true));
    }

    private IEnumerator RefreshStats()
    {
        OnlineClient.ServerStats stats = null;
        yield return client.FetchStats(s => stats = s);
        if (statsText == null)
        {
            yield break;
        }
        SetText(statsText, stats == null
            ? ""
            : "<color=" + Hex(Green) + ">●</color> <b>" + stats.online + "</b> " + Loc.T("online")
              + "   <color=" + Hex(Blue) + ">●</color> <b>" + stats.rooms + "</b> " + Loc.T("salas")
              + "   <color=" + Hex(Orange) + ">●</color> <b>" + stats.today + "</b> " + Loc.T("hoje"));
    }

    private IEnumerator RefreshRooms(bool silent = false)
    {
        if (busy)
        {
            yield break;
        }
        busy = true;
        nextAutoRefresh = Time.unscaledTime + AutoRefreshSeconds;
        StartCoroutine(RefreshStats());
        if (!silent)
        {
            SetListStatus("Procurando salas…");
        }
        List<OnlineClient.RoomInfo> rooms = null;
        string error = null;
        yield return client.ListRooms((r, e) =>
        {
            rooms = r;
            error = e;
        });
        busy = false;
        nextAutoRefresh = Time.unscaledTime + AutoRefreshSeconds;
        if (error != null)
        {
            // atualização automática com erro: mantém a lista que já está na tela
            if (!silent || roomList.childCount == 0)
            {
                ClearChildren(roomList);
                SetListStatus("Não deu para listar as salas.\n" + error);
            }
            yield break;
        }
        ClearChildren(roomList);
        string region = EffectiveRegion();
        var shown = rooms.Where(r => showAllRegions || string.IsNullOrEmpty(region) || r.region == region)
            .OrderBy(r => r.inGame)
            .ThenByDescending(r => r.players)
            .ToList();
        var waiting = shown.Where(r => !r.inGame).ToList();
        var playing = shown.Where(r => r.inGame).ToList();
        if (waiting.Count > 0)
        {
            AddSection(Loc.T("Abertas") + "  <color=#ffffff88>" + waiting.Count + "</color>", Green);
            foreach (var r in waiting)
            {
                AddRoomRow(r);
            }
        }
        if (playing.Count > 0)
        {
            AddSection(Loc.T("Em partida") + "  <color=#ffffff88>" + playing.Count + "</color>", Orange);
            foreach (var r in playing)
            {
                AddRoomRow(r);
            }
        }
        if (shown.Count == 0)
        {
            SetListStatus(rooms.Count == 0
                ? "Nenhuma sala aberta. Crie uma!"
                : $"Nenhuma sala em {RegionLabel(region)}. Veja todas as regiões ou crie uma!");
        }
        else
        {
            SetListStatus("");
        }
    }

    private IEnumerator CreateRoom(bool isPublic)
    {
        if (busy || !SaveName())
        {
            yield break;
        }
        busy = true;
        ShowToast("Criando sala…");
        string code = null, error = null;
        string password = passwordField != null ? (passwordField.text ?? "").Trim() : "";
        yield return client.CreateRoom(Loc.T("Sala de ") + OnlineClient.PlayerName, isPublic, password, (c, e) =>
        {
            code = c;
            error = e;
        });
        busy = false;
        if (error != null || string.IsNullOrEmpty(code))
        {
            ShowToast("Não deu para criar a sala: " + error);
            yield break;
        }
        JoinRoom(code);
    }

    private void JoinRoom(string code, bool locked = false)
    {
        if (!SaveName())
        {
            return;
        }
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length != 5)
        {
            ShowToast("O código da sala tem 5 letras/números.");
            return;
        }
        string password = passwordField != null ? (passwordField.text ?? "").Trim() : "";
        if (locked && password.Length == 0)
        {
            ShowToast("Esta sala tem senha: digite no campo Senha da sala.");
            return;
        }
        ShowToast("Entrando na sala " + code + "…");
        client.Join(code, password);
    }

    private bool SaveName()
    {
        string name = (nameField.text ?? "").Trim();
        if (name.Length == 0)
        {
            ShowToast("Escolha um nome antes de entrar.");
            return false;
        }
        OnlineClient.PlayerName = name;
        return true;
    }

    private void OnLeftRoom()
    {
        if (IsOpen)
        {
            ShowView(false);
            StartCoroutine(RefreshRooms());
        }
    }

    private string EffectiveRegion()
    {
        string r = OnlineClient.Region;
        return string.IsNullOrEmpty(r) ? (client.detectedRegion ?? "") : r;
    }

    private static string RegionLabel(string code)
    {
        foreach (var r in Regions)
        {
            if (r.code == code && code != "")
            {
                return r.label;
            }
        }
        return string.IsNullOrEmpty(code) ? "sua região" : code;
    }

    // ------------------------------------------------------------------ interface: estrutura

    private void Build()
    {
        Transform canvas = MakeCanvas(transform, "OnlineCanvas", 410);
        panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas, false);
        Stretch((RectTransform)panel.transform);
        // fundo como o do menu de pausa: foto desfocada da tela atrás, escurecida
        panel.GetComponent<Image>().color = Color.clear;
        blurBackground = NewRect("Blur", panel.transform).gameObject.AddComponent<RawImage>();
        Stretch(blurBackground.rectTransform);
        blurBackground.color = new Color(0f, 0f, 0f, 0.55f);

        // barra do topo: voltar | título | ping
        var back = MakeBackButton(panel.transform, OnBack);
        Place((RectTransform)back.transform, new Vector2(0f, 1f), new Vector2(30f, -14f), new Vector2(100f, 100f));

        titleText = MakeText(panel.transform, "Online", 52, Color.white);
        titleText.alignment = TextAnchor.MiddleCenter;
        Place(titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(1000f, 92f));

        pingText = MakeText(panel.transform, "", 30, Muted);
        pingText.alignment = TextAnchor.MiddleRight;
        Place(pingText.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -18f), new Vector2(300f, 92f));

        // opções (idioma, servidores...): só na vista de salas, no canto de cima à direita
        optionsButton = Tint(MakeButton(panel.transform, "Opções", 30, ShowOptions), Purple);
        Place((RectTransform)optionsButton.transform, new Vector2(1f, 1f), new Vector2(-30f, -20f), new Vector2(280f, 80f), new Vector2(1f, 1f));

        BuildLobbyView();
        BuildRoomView();
        BuildRegionMenu();
        BuildOptions();

        // aviso temporário no rodapé
        var pill = NewRect("Toast", panel.transform);
        pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0.5f, 0f);
        pill.anchoredPosition = new Vector2(0f, 24f);
        var pillImg = pill.gameObject.AddComponent<Image>();
        pillImg.sprite = Rounded;
        pillImg.type = Image.Type.Sliced;
        pillImg.color = new Color(0.16f, 0.15f, 0.22f, 0.97f);
        pillImg.raycastTarget = false;
        var hlg = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(40, 40, 12, 12);
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        var fit = pill.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        toastText = MakeText(pill, "", 28, Color.white);
        toastText.alignment = TextAnchor.MiddleCenter;
        toast = pill.gameObject;
        toast.SetActive(false);

        panel.SetActive(false);
    }

    private void BuildLobbyView()
    {
        lobbyView = NewRect("Lobby", panel.transform).gameObject;
        var root = (RectTransform)lobbyView.transform;
        Stretch(root);
        root.offsetMax = new Vector2(0f, -128f);

        // coluna da esquerda: jogador, região, criar, código
        var left = MakePanel(root, "Left", Card).rectTransform;
        left.anchorMin = new Vector2(0f, 0f);
        left.anchorMax = new Vector2(0f, 1f);
        left.pivot = new Vector2(0f, 1f);
        left.offsetMin = new Vector2(30f, 30f);
        left.offsetMax = new Vector2(30f + 560f, 0f);

        float y = -40f;
        nameField = MakeInputField(left, "Seu nome", 30f, 36);
        nameField.characterLimit = 24;
        nameField.text = OnlineClient.PlayerName;
        Row((RectTransform)nameField.transform, ref y, 80f);

        regionButton = Tint(MakeButton(left, "", 36, () => ToggleMenu(regionMenu)), Blue);
        Row((RectTransform)regionButton.transform, ref y, 92f);

        y -= 10f;
        // criar sala: pública (verde) e privada (roxo), do mesmo tamanho
        var createPublic = Tint(MakeButton(left, "Criar sala", 40, () => StartCoroutine(CreateRoom(true)), light: true), Green);
        Row((RectTransform)createPublic.transform, ref y, 92f);
        var createPrivate = Tint(MakeButton(left, "Sala privada", 40, () => StartCoroutine(CreateRoom(false))), Purple);
        Row((RectTransform)createPrivate.transform, ref y, 92f);

        // senha da sala: vale ao criar (sala protegida) e ao entrar numa sala com senha
        passwordField = MakeInputField(left, "Senha (opcional)", 30f, 30);
        passwordField.contentType = InputField.ContentType.Password;
        passwordField.characterLimit = 40;
        Row((RectTransform)passwordField.transform, ref y, 76f);

        y -= 10f;
        codeField = MakeInputField(left, "ABC12", 200f, 40);
        codeField.characterLimit = 5;
        codeField.characterValidation = InputField.CharacterValidation.Alphanumeric;
        codeField.onValueChanged.AddListener(s =>
        {
            string up = s.ToUpperInvariant();
            if (up != s)
            {
                codeField.text = up;
            }
        });
        Row((RectTransform)codeField.transform, ref y, 78f);
        var join = Tint(MakeButton(codeField.transform, "Entrar", 38, () => JoinRoom(codeField.text), light: true), Green);
        Place((RectTransform)join.transform, new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(230f, 70f), new Vector2(1f, 0.5f));

        // coluna da direita: salas públicas
        var right = NewRect("Rooms", root);
        right.anchorMin = Vector2.zero;
        right.anchorMax = Vector2.one;
        right.offsetMin = new Vector2(30f + 560f + 30f, 30f);
        right.offsetMax = new Vector2(-30f, 0f);

        var header = MakeText(right, "Salas", 46, Color.white);
        Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(200f, 80f));

        // números públicos do servidor (colorido): online agora, salas com jogadores, ativos hoje
        statsText = MakeText(right, "", 28, Muted);
        // telas 16:9 têm a coluna mais estreita: os números ficam numa linha própria, abaixo do título
        Place(statsText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -86f), new Vector2(900f, 40f));

        var refresh = Tint(MakeButton(right, "Atualizar", 34, () => StartCoroutine(RefreshRooms())), Blue);
        Place((RectTransform)refresh.transform, new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(290f, 84f));
        allRegionsButton = Tint(MakeButton(right, "Todas", 34, () =>
        {
            showAllRegions = !showAllRegions;
            UpdateRegionLabels();
            StartCoroutine(RefreshRooms());
        }), Orange);
        Place((RectTransform)allRegionsButton.transform, new Vector2(1f, 1f), new Vector2(-310f, 0f), new Vector2(250f, 84f));

        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        scrollGo.transform.SetParent(right, false);
        var scrt = (RectTransform)scrollGo.transform;
        Stretch(scrt);
        scrt.offsetMax = new Vector2(0f, -136f);
        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 60f;
        var viewport = NewRect("Viewport", scrollGo.transform);
        Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);
        scroll.viewport = viewport;
        roomList = NewRect("Content", viewport);
        roomList.anchorMin = new Vector2(0f, 1f);
        roomList.anchorMax = new Vector2(1f, 1f);
        roomList.pivot = new Vector2(0.5f, 1f);
        roomList.sizeDelta = Vector2.zero;
        var vlg = roomList.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 14f;
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;
        roomList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = roomList;

        roomListStatus = MakeText(scrollGo.transform, "", 38, Muted);
        roomListStatus.alignment = TextAnchor.MiddleCenter;
        roomListStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
        Stretch(roomListStatus.rectTransform);
    }

    private void BuildRoomView()
    {
        roomView = NewRect("Room", panel.transform).gameObject;
        var root = (RectTransform)roomView.transform;
        Stretch(root);
        root.offsetMax = new Vector2(0f, -128f);

        // esquerda: código, informações, fase e ações
        var left = MakePanel(root, "Left", Card).rectTransform;
        left.anchorMin = new Vector2(0f, 0f);
        left.anchorMax = new Vector2(0f, 1f);
        left.pivot = new Vector2(0f, 1f);
        left.offsetMin = new Vector2(30f, 30f);
        left.offsetMax = new Vector2(30f + 640f, 0f);

        // topo: código da sala (para passar aos amigos) e onde o servidor está
        var codeLabel = MakeText(left, "Código", 26, Muted);
        codeLabel.alignment = TextAnchor.MiddleCenter;
        Place(codeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -26f), new Vector2(580f, 36f), new Vector2(0f, 1f));
        roomCodeText = MakeText(left, "", 80, Blue);
        roomCodeText.alignment = TextAnchor.MiddleCenter;
        Place(roomCodeText.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -60f), new Vector2(580f, 80f), new Vector2(0f, 1f));
        roomInfoText = MakeText(left, "", 26, Muted);
        roomInfoText.alignment = TextAnchor.MiddleCenter;
        Place(roomInfoText.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -142f), new Vector2(580f, 36f), new Vector2(0f, 1f));

        // grupo "Fase": a fase da sala, quem escolhe e a fila
        var levelCard = NewGroup(left, "Fase", -190f, 284f, Blue);
        levelText = MakeText(levelCard, "", 34, Color.white);
        levelText.horizontalOverflow = HorizontalWrapMode.Wrap;
        levelText.verticalOverflow = VerticalWrapMode.Truncate;
        Place(levelText.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -44f), new Vector2(548f, 116f), new Vector2(0f, 1f));
        // anfitrião e líder: Escolher / + Fila / Sugestões; os outros jogadores: Sugerir fase / Sugestões
        chooseLevelButton = Tint(MakeButton(levelCard, "Escolher", 28, () => ShowLevelPicker(false)), Blue);
        Place((RectTransform)chooseLevelButton.transform, new Vector2(0f, 1f), new Vector2(16f, -150f), new Vector2(176f, 68f), new Vector2(0f, 1f));
        queueAddButton = Tint(MakeButton(levelCard, "+ Fila", 28, () => ShowLevelPicker(true)), Blue);
        Place((RectTransform)queueAddButton.transform, new Vector2(0f, 1f), new Vector2(204f, -150f), new Vector2(176f, 68f), new Vector2(0f, 1f));
        suggestLevelButton = Tint(MakeButton(levelCard, "Sugerir", 30, () => ShowLevelPicker(false, true)), Green);
        Place((RectTransform)suggestLevelButton.transform, new Vector2(0f, 1f), new Vector2(16f, -150f), new Vector2(268f, 68f), new Vector2(0f, 1f));
        suggestionsButton = Tint(MakeButton(levelCard, "Sugestões", 26, ShowSuggestions), Purple);
        Place((RectTransform)suggestionsButton.transform, new Vector2(0f, 1f), new Vector2(392f, -150f), new Vector2(176f, 68f), new Vector2(0f, 1f));
        queueText = MakeText(levelCard, "", 24, Muted);
        queueText.horizontalOverflow = HorizontalWrapMode.Wrap;
        queueText.verticalOverflow = VerticalWrapMode.Truncate;
        Place(queueText.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -226f), new Vector2(360f, 52f), new Vector2(0f, 1f));
        queueClearButton = Tint(MakeButton(levelCard, "Limpar", 26, () => client.SetQueue(new Newtonsoft.Json.Linq.JArray())), Danger);
        Place((RectTransform)queueClearButton.transform, new Vector2(0f, 1f), new Vector2(392f, -222f), new Vector2(176f, 56f), new Vector2(0f, 1f));

        // grupo "Modificadores": o anfitrião escolhe, os outros só veem
        var modsCard = NewGroup(left, "Modificadores", -488f, 118f, Orange);
        immortalButton = Tint(MakeButton(modsCard, "Imortal", 30, ToggleImmortal), Orange);
        Place((RectTransform)immortalButton.transform, new Vector2(0f, 1f), new Vector2(16f, -46f), new Vector2(268f, 68f), new Vector2(0f, 1f));
        speedButton = Tint(MakeButton(modsCard, "Velocidade", 30, CycleSpeed), Orange);
        Place((RectTransform)speedButton.transform, new Vector2(0f, 1f), new Vector2(296f, -46f), new Vector2(268f, 68f), new Vector2(0f, 1f));
        modsText = MakeText(modsCard, "", 26, Muted);
        modsText.alignment = TextAnchor.MiddleCenter;
        Place(modsText.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -48f), new Vector2(548f, 58f), new Vector2(0f, 1f));

        // botões de baixo
        var leave = Tint(MakeButton(left, "Sair", 38, () => client.Leave()), Danger);
        Place((RectTransform)leave.transform, new Vector2(0f, 0f), new Vector2(30f, 22f), new Vector2(270f, 88f));
        readyButton = Tint(MakeButton(left, "Pronto", 36, () =>
        {
            var me = client.GetPlayer(client.myId);
            client.SetReady(me == null || !me.ready);
        }, light: true), Green);
        Place((RectTransform)readyButton.transform, new Vector2(1f, 0f), new Vector2(-30f, 22f), new Vector2(300f, 88f));

        // direita: jogadores
        var right = NewRect("Players", root);
        right.anchorMin = Vector2.zero;
        right.anchorMax = Vector2.one;
        right.offsetMin = new Vector2(30f + 640f + 30f, 30f);
        right.offsetMax = new Vector2(-30f, 0f);
        playersHeader = MakeText(right, "Jogadores", 44, Color.white);
        Place(playersHeader.rectTransform, new Vector2(0f, 1f), Vector2.zero, new Vector2(700f, 80f));
        playerList = NewRect("List", right);
        playerList.anchorMin = new Vector2(0f, 1f);
        playerList.anchorMax = new Vector2(1f, 1f);
        playerList.pivot = new Vector2(0.5f, 1f);
        playerList.sizeDelta = Vector2.zero; // sem isto o RectTransform novo traz 100 de largura a mais e a lista invade o painel da esquerda
        playerList.anchoredPosition = new Vector2(0f, -96f);
        var vlg = playerList.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = PlayerRowSpacing;
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;
        playerList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        BuildChat(right);

        // começar fica embaixo, à direita, longe dos botões da coluna da sala (só o anfitrião vê)
        // fora de partida: começa; com a partida em andamento (anfitrião voltou à sala): encerra para todos
        startButton = Tint(MakeButton(right, "Começar partida", 40, () =>
        {
            if (client.inGame)
            {
                OnlineMatch.Instance.EndMatch();
            }
            else
            {
                client.StartGame();
            }
        }, light: true), Green);
        Place((RectTransform)startButton.transform, new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(460f, 92f));
    }

    // caixa clara com título, para agrupar itens da sala; devolve o corpo onde ficam os controles
    private RectTransform NewGroup(RectTransform parent, string title, float top, float height, Color accent)
    {
        var card = PortUi.MakePanel(parent, "Group", new Color(accent.r, accent.g, accent.b, 0.09f)).rectTransform;
        Place(card, new Vector2(0f, 1f), new Vector2(30f, top), new Vector2(580f, height), new Vector2(0f, 1f));
        var head = MakeText(card, title, 26, accent);
        Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -8f), new Vector2(548f, 36f), new Vector2(0f, 1f));
        return card;
    }

    private void BuildRegionMenu()
    {
        regionMenu = new GameObject("RegionMenu", typeof(RectTransform), typeof(Image), typeof(Button));
        regionMenu.transform.SetParent(panel.transform, false);
        Stretch((RectTransform)regionMenu.transform);
        regionMenu.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.5f);
        regionMenu.GetComponent<Button>().onClick.AddListener(() => regionMenu.SetActive(false));
        regionMenuList = MakePanel(regionMenu.transform, "List", new Color(0.12f, 0.11f, 0.17f, 1f)).rectTransform;
        Place(regionMenuList, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 0f));
        var vlg = regionMenuList.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(10, 10, 10, 10);
        vlg.spacing = 6f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        regionMenuList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        foreach (var r in Regions)
        {
            string code = r.code;
            var b = MakeButton(regionMenuList, r.label, 34, () =>
            {
                OnlineClient.Region = code;
                regionMenu.SetActive(false);
                UpdateRegionLabels();
                StartCoroutine(RefreshRooms());
            });
            b.gameObject.AddComponent<LayoutElement>().preferredHeight = 80f;
        }
        regionMenu.SetActive(false);
    }

    // ------------------------------------------------------------------ interface: conteúdo

    private void ShowView(bool inRoom)
    {
        lobbyView.SetActive(!inRoom);
        roomView.SetActive(inRoom);
        regionMenu.SetActive(false);
        optionsButton.gameObject.SetActive(!inRoom);
        if (optionsView != null)
        {
            optionsView.SetActive(false);
        }
        if (levelPicker != null)
        {
            levelPicker.SetActive(false);
        }
        if (suggestView != null)
        {
            suggestView.SetActive(false);
        }
        SetText(titleText, inRoom ? (client.roomName ?? "Sala") : "Online");
        if (inRoom)
        {
            RebuildChat();
            RefreshRoom();
        }
        else
        {
            UpdateRegionLabels();
        }
    }

    private void UpdateRegionLabels()
    {
        string chosen = OnlineClient.Region;
        string label = string.IsNullOrEmpty(chosen)
            ? $"Automática ({RegionLabel(client.detectedRegion ?? "")})"
            : RegionLabel(chosen);
        var t = regionButton.GetComponentInChildren<Text>();
        if (t == null)
        {
            t = MakeText(regionButton.transform, "", 34, Color.white);
            t.alignment = TextAnchor.MiddleCenter;
            Stretch(t.rectTransform);
        }
        SetText(t, label + "  v");
        for (int i = 0; i < regionMenuList.childCount; i++)
        {
            var b = regionMenuList.GetChild(i).GetComponent<Button>();
            if (b != null)
            {
                SetSelected(b, Regions[i].code == chosen, Color.clear);
            }
        }
        SetSelected(allRegionsButton, showAllRegions, DarkTile);
    }

    private void RefreshRoom()
    {
        if (!IsOpen)
        {
            return;
        }
        bool inRoom = client.state == OnlineClient.State.InRoom;
        if (inRoom != roomView.activeSelf)
        {
            ShowView(inRoom);
            return;
        }
        if (!inRoom)
        {
            return;
        }
        SetText(titleText, client.roomName ?? "Sala");
        SetText(roomCodeText, client.roomCode ?? "");
        string where = RegionLabel(client.roomRegion ?? "");
        SetText(roomInfoText, string.IsNullOrEmpty(client.roomColo) ? where : $"{where} · servidor {client.roomColo}");

        var level = client.level;
        string title = level?.Value<string>("title");
        string artist = level?.Value<string>("artist");
        var match = OnlineMatch.Instance;
        string status;
        switch (match.levelState)
        {
            case OnlineMatch.LevelState.Checking:
                status = "<color=#ffffff88>Procurando a fase…</color>";
                break;
            case OnlineMatch.LevelState.Downloading:
                status = $"<color=#7fb2ff>Baixando {match.downloadProgress * 100f:0}%</color>";
                break;
            case OnlineMatch.LevelState.Ready:
                status = "<color=#8be28b>Fase pronta neste aparelho</color>";
                break;
            case OnlineMatch.LevelState.Missing:
            case OnlineMatch.LevelState.Failed:
                status = $"<color=#ff6b52>{match.levelError}</color>";
                break;
            default:
                status = "";
                break;
        }
        SetText(levelText, string.IsNullOrEmpty(title)
            ? "<color=#ffffff88>Nenhuma fase escolhida</color>"
            : title + (string.IsNullOrEmpty(artist) ? "" : $"  <color=#ffffff88>{artist}</color>") + "\n<size=38>" + status + "</size>");
        RefreshLevelButtons();
        if (!client.canPick && levelPicker != null && levelPicker.activeSelf && !pickingForSuggest)
        {
            levelPicker.SetActive(false); // perdeu a liderança com o seletor de fases aberto
        }
        RefreshMods();
        RefreshQueue();

        ClearChildren(playerList);
        foreach (var p in client.players)
        {
            AddPlayerRow(p);
        }
        SetText(playersHeader, Loc.T("Jogadores") + "  <color=" + Hex(Gold) + ">" + client.players.Count + "</color><color=#ffffff66>/" + OnlineClient.MaxPlayers + "</color>");

        var me = client.GetPlayer(client.myId);
        bool ready = me != null && me.ready;
        SetText(readyButton.GetComponentInChildren<Text>(), ready ? "Não estou pronto" : "Pronto");
        SetSelected(readyButton, !ready, DarkTile);
        // só dá para ficar pronto com a fase instalada neste aparelho
        readyButton.interactable = ready || match.levelState == OnlineMatch.LevelState.Ready;
        bool allReady = client.players.Count > 0 && client.players.All(p => p.ready);
        startButton.gameObject.SetActive(client.isHost);
        // o chat começa logo abaixo do último jogador e vai até o fim da coluna
        float listBottom = 96f + client.players.Count * (RowHeight + PlayerRowSpacing) + 12f;
        chatPanel.offsetMin = new Vector2(chatPanel.offsetMin.x, 0f);
        chatPanel.offsetMax = new Vector2(chatPanel.offsetMax.x, -listBottom);
        startButton.interactable = client.inGame || (allReady && level != null);
        string startLabel = client.inGame ? "Encerrar partida" : "Começar partida";
        var startText = startButton.GetComponentInChildren<Text>();
        if (startText.text != Loc.T(startLabel))
        {
            SetText(startText, startLabel);
        }
        readyButton.gameObject.SetActive(!client.inGame);

        RefreshSuggestions();

        if (match.resultsUnseen && match.lastResults != null)
        {
            ShowResults(match.lastResults);
        }
    }

    // ------------------------------------------------------------------ líder e sugestões de fases

    private void RefreshLevelButtons()
    {
        bool pick = client.canPick;
        chooseLevelButton.gameObject.SetActive(pick);
        suggestLevelButton.gameObject.SetActive(!pick && !client.isSpectator);
        var rt = (RectTransform)suggestionsButton.transform;
        rt.anchoredPosition = pick ? new Vector2(392f, -150f) : new Vector2(296f, -150f);
        rt.sizeDelta = pick ? new Vector2(176f, 68f) : new Vector2(268f, 68f);
    }

    private void ShowSuggestions()
    {
        if (client.state != OnlineClient.State.InRoom)
        {
            return;
        }
        if (suggestView == null)
        {
            BuildSuggestions();
        }
        suggestView.SetActive(true);
        suggestView.transform.SetAsLastSibling();
        suggestSignature = null;
        RefreshSuggestions();
    }

    private void BuildSuggestions()
    {
        suggestView = new GameObject("Suggestions", typeof(RectTransform), typeof(Image), typeof(Button));
        suggestView.transform.SetParent(panel.transform, false);
        Stretch((RectTransform)suggestView.transform);
        suggestView.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        suggestView.GetComponent<Button>().onClick.AddListener(() => suggestView.SetActive(false));

        var box = PortUi.MakePanel(suggestView.transform, "SuggestBox", new Color(0.07f, 0.065f, 0.1f, 0.98f)).rectTransform;
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(1200f, 760f);
        box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // toques na caixa não fecham

        var title = MakeText(box, "Sugestões de fases", 44, Color.white);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -20f), new Vector2(800f, 80f));
        suggestHint = MakeText(box, "", 26, Muted);
        Place(suggestHint.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -96f), new Vector2(1140f, 40f));
        var close = MakeButton(box, "Fechar", 30, () => suggestView.SetActive(false));
        Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-30f, -22f), new Vector2(240f, 80f), new Vector2(1f, 1f));

        suggestAddButton = MakeButton(box, "Sugerir uma fase", 32, () => ShowLevelPicker(false, true), light: true);
        Place((RectTransform)suggestAddButton.transform, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(520f, 92f), new Vector2(0.5f, 0f));

        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        scrollGo.transform.SetParent(box, false);
        var scrt = (RectTransform)scrollGo.transform;
        Stretch(scrt);
        scrt.offsetMin = new Vector2(30f, 140f);
        scrt.offsetMax = new Vector2(-30f, -150f);
        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 60f;
        var viewport = NewRect("Viewport", scrollGo.transform);
        Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);
        scroll.viewport = viewport;
        suggestList = NewRect("Content", viewport);
        suggestList.anchorMin = new Vector2(0f, 1f);
        suggestList.anchorMax = new Vector2(1f, 1f);
        suggestList.pivot = new Vector2(0.5f, 1f);
        suggestList.sizeDelta = Vector2.zero;
        var vlg = suggestList.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 10f;
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;
        suggestList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = suggestList;
        suggestView.SetActive(false);
    }

    // atualiza o rótulo do botão e, com a janela aberta, as linhas (só quando a lista ou as permissões mudaram)
    private void RefreshSuggestions()
    {
        if (suggestionsButton != null)
        {
            int n = client.suggestions.Count;
            SetText(suggestionsButton.GetComponentInChildren<Text>(), n > 0 ? "Sugestões (" + n + ")" : "Sugestões");
        }
        if (suggestView == null || !suggestView.activeSelf)
        {
            return;
        }
        string sig = string.Join(",", client.suggestions.Select(x => x.id.ToString()).ToArray()) + "|" + client.canPick + "|" + client.myId + "|" + client.isSpectator + "|" + client.inGame;
        if (sig == suggestSignature)
        {
            return;
        }
        suggestSignature = sig;
        ClearChildren(suggestList);
        SetText(suggestHint, client.canPick
            ? "Você pode tocar agora, colocar na fila ou recusar."
            : "O anfitrião ou o líder das fases aceita ou recusa. Você pode retirar as suas.");
        suggestAddButton.gameObject.SetActive(client.state == OnlineClient.State.InRoom && !client.isSpectator);
        if (client.suggestions.Count == 0)
        {
            var empty = MakeText(suggestList, "Nenhuma sugestão ainda.", 32, Muted);
            empty.alignment = TextAnchor.MiddleCenter;
            empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
            return;
        }
        foreach (var sg in client.suggestions.ToList())
        {
            AddSuggestionRow(sg);
        }
    }

    private void AddSuggestionRow(OnlineClient.Suggestion sg)
    {
        var row = MakePanel(suggestList, "Suggestion " + sg.id, Card).rectTransform;
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 108f;
        int id = sg.id;
        bool mine = sg.by == client.myId;
        string levelTitle = ChatFilter.Clean(StripTags(sg.level.Value<string>("title") ?? "?"));
        string artist = ChatFilter.Clean(StripTags(sg.level.Value<string>("artist") ?? ""));
        string who = ChatFilter.Clean(sg.byName);

        // quantos botões: anfitrião/líder têm três; quem sugeriu (sem poder de escolha) tem um
        float buttons = client.canPick ? 3 * 150f + 2 * 10f + 20f : mine ? 170f + 20f : 0f;
        var t = MakeText(row, levelTitle, 34, Color.white);
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        Stretch(t.rectTransform);
        t.rectTransform.offsetMin = new Vector2(24f, 54f);
        t.rectTransform.offsetMax = new Vector2(-(buttons + 10f), -4f);
        var sub = MakeText(row, "por " + who + (artist.Length > 0 ? "  ·  " + artist : ""), 26, new Color(1f, 1f, 1f, 0.55f));
        sub.horizontalOverflow = HorizontalWrapMode.Wrap;
        sub.verticalOverflow = VerticalWrapMode.Truncate;
        Stretch(sub.rectTransform);
        sub.rectTransform.offsetMin = new Vector2(24f, 4f);
        sub.rectTransform.offsetMax = new Vector2(-(buttons + 10f), -56f);

        if (client.canPick)
        {
            var reject = MakeButton(row, "Recusar", 24, () => client.RemoveSuggestion(id));
            Place((RectTransform)reject.transform, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(150f, 52f), new Vector2(1f, 0.5f));
            var queue = MakeButton(row, "Enfileirar", 24, () => client.AcceptSuggestion(id, false));
            Place((RectTransform)queue.transform, new Vector2(1f, 0.5f), new Vector2(-170f, 0f), new Vector2(150f, 52f), new Vector2(1f, 0.5f));
            var play = MakeButton(row, "Tocar agora", 24, () => client.AcceptSuggestion(id, true), light: true);
            Place((RectTransform)play.transform, new Vector2(1f, 0.5f), new Vector2(-330f, 0f), new Vector2(150f, 52f), new Vector2(1f, 0.5f));
            play.interactable = !client.inGame;
        }
        else if (mine)
        {
            var withdraw = MakeButton(row, "Retirar", 26, () => client.RemoveSuggestion(id));
            Place((RectTransform)withdraw.transform, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(170f, 56f), new Vector2(1f, 0.5f));
        }
    }

    // ------------------------------------------------------------------ chat da sala

    private Text playersHeader;
    private RectTransform chatPanel;
    private const float PlayerRowHeight = 60f;

    // com mais de 5 jogadores as linhas ficam mais baixas, para a lista e o chat caberem na coluna
    private float RowHeight => client.players.Count > 5 ? 50f : PlayerRowHeight;
    private const float PlayerRowSpacing = 6f;
    private RectTransform chatContent;
    private ScrollRect chatScroll;
    private InputField chatField;

    private void BuildChat(RectTransform right)
    {
        // embaixo da lista de jogadores (4 linhas), em cima do botão de começar
        chatPanel = MakePanel(right, "Chat", new Color(0f, 0f, 0f, 0.35f)).rectTransform;
        chatPanel.anchorMin = new Vector2(0f, 0f);
        chatPanel.anchorMax = new Vector2(1f, 1f);
        chatPanel.offsetMin = new Vector2(0f, 120f);
        chatPanel.offsetMax = new Vector2(0f, -470f);

        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        scrollGo.transform.SetParent(chatPanel, false);
        var scrt = (RectTransform)scrollGo.transform;
        Stretch(scrt);
        scrt.offsetMin = new Vector2(20f, 96f);
        scrt.offsetMax = new Vector2(-20f, -12f);
        chatScroll = scrollGo.GetComponent<ScrollRect>();
        chatScroll.horizontal = false;
        chatScroll.scrollSensitivity = 40f;
        var viewport = NewRect("Viewport", scrollGo.transform);
        Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);
        chatScroll.viewport = viewport;
        chatContent = NewRect("Content", viewport);
        chatContent.anchorMin = new Vector2(0f, 1f);
        chatContent.anchorMax = new Vector2(1f, 1f);
        chatContent.pivot = new Vector2(0.5f, 1f);
        chatContent.sizeDelta = Vector2.zero;
        var vlg = chatContent.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 4f;
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;
        chatContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        chatScroll.content = chatContent;

        chatField = MakeInputField(chatPanel, "Escreva uma mensagem…", 30f, 32);
        chatField.characterLimit = 140;
        var frt = (RectTransform)chatField.transform;
        frt.anchorMin = new Vector2(0f, 0f);
        frt.anchorMax = new Vector2(1f, 0f);
        frt.pivot = new Vector2(0.5f, 0f);
        frt.offsetMin = new Vector2(16f, 12f);
        frt.offsetMax = new Vector2(-220f, 84f);
        chatField.onEndEdit.AddListener(_ =>
        {
            // Enter no teclado (PC) ou "concluído" no teclado na tela envia
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                (TouchScreenKeyboard.isSupported && chatField.touchScreenKeyboard != null &&
                 chatField.touchScreenKeyboard.status == TouchScreenKeyboard.Status.Done))
            {
                SendChat();
            }
        });
        var send = Tint(MakeButton(chatPanel, "Enviar", 32, SendChat, light: true), Blue);
        Place((RectTransform)send.transform, new Vector2(1f, 0f), new Vector2(-12f, 8f), new Vector2(240f, 80f), new Vector2(1f, 0f));
    }

    private void SendChat()
    {
        string text = (chatField.text ?? "").Trim();
        if (text.Length == 0 || client.state != OnlineClient.State.InRoom)
        {
            return;
        }
        client.SendChat(text); // o servidor devolve para todos (inclusive quem mandou), e aí entra no histórico
        chatField.text = "";
    }

    private void RebuildChat()
    {
        if (chatContent == null)
        {
            return;
        }
        ClearChildren(chatContent);
        foreach (var line in client.chatLog)
        {
            AddChatLine(line);
        }
        ScrollChatToEnd();
    }

    private void AppendChat(OnlineClient.ChatLine line)
    {
        if (chatContent == null)
        {
            return;
        }
        // mantém só o tamanho do histórico na tela
        while (chatContent.childCount >= OnlineClient.ChatHistory)
        {
            DestroyImmediate(chatContent.GetChild(0).gameObject);
        }
        AddChatLine(line);
        ScrollChatToEnd();
    }

    private void AddChatLine(OnlineClient.ChatLine line)
    {
        // o texto dos jogadores não pode virar formatação (cores, tamanhos...): "<" com um espaço invisível
        string safe = ((line.system ? line.text : ChatFilter.Clean(line.text)) ?? "").Replace("<", "<\u200B");
        string text = line.system
            ? $"<color=#ffffff77><i>{safe}</i></color>"
            : $"<color={(line.mine ? "#8be28b" : "#ffd166")}>{(ChatFilter.Clean(line.name) ?? "").Replace("<", "<\u200B")}:</color>  {safe}";
        var t = MakeText(chatContent, text, 28, Color.white);
        t.gameObject.name = "ChatLine"; // o texto dos jogadores não é traduzido (Loc)
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.alignment = TextAnchor.UpperLeft;
        // a altura de cada mensagem vem da própria lista (VerticalLayoutGroup controla a altura dos filhos);
        // um ContentSizeFitter aqui brigava com ela e deixava as linhas com altura zero, uma em cima da outra
    }

    private void ScrollChatToEnd()
    {
        Canvas.ForceUpdateCanvases();
        if (chatContent != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(chatContent);
        }
        if (chatScroll != null)
        {
            chatScroll.verticalNormalizedPosition = 0f;
        }
    }

    // ------------------------------------------------------------------ placar da última partida

    private GameObject resultsPanel;

    private void ShowResults(Newtonsoft.Json.Linq.JArray results)
    {
        OnlineMatch.Instance.resultsUnseen = false;
        if (resultsPanel != null)
        {
            Destroy(resultsPanel);
        }
        resultsPanel = new GameObject("Results", typeof(RectTransform), typeof(Image));
        resultsPanel.transform.SetParent(panel.transform, false);
        Stretch((RectTransform)resultsPanel.transform);
        resultsPanel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

        var box = MakePanel(resultsPanel.transform, "Box", new Color(0.09f, 0.08f, 0.13f, 1f)).rectTransform;
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        // com muitos jogadores as linhas ficam mais baixas e as letras menores, para o placar caber na tela
        float step = Mathf.Min(120f, 560f / Mathf.Max(1, results.Count));
        float fs = step < 100f ? 0.7f : 1f;
        box.sizeDelta = new Vector2(1250f, 160f + results.Count * step + 120f);

        var title = MakeText(box, "Resultado da partida", 52, Color.white);
        title.alignment = TextAnchor.MiddleCenter;
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(1100f, 100f));

        float y = -140f;
        int pos = 0;
        foreach (var row in results)
        {
            pos++;
            bool finished = row.Value<bool>("finished");
            bool left = row.Value<bool?>("left") ?? false;
            bool quit = row.Value<bool?>("quit") ?? false;
            int deaths = row.Value<int?>("deaths") ?? 0;
            float acc = row.Value<float?>("acc") ?? -1f;
            float progress = row.Value<float?>("progress") ?? 0f;
            int id = row.Value<int>("id");

            var line = MakePanel(box, "Row", pos == 1 && finished ? new Color(1f, 0.82f, 0.4f, 0.16f) : Card).rectTransform;
            line.anchorMin = new Vector2(0f, 1f);
            line.anchorMax = new Vector2(1f, 1f);
            line.pivot = new Vector2(0.5f, 1f);
            line.offsetMin = new Vector2(30f, y - (step - 15f));
            line.offsetMax = new Vector2(-30f, y);
            y -= step;

            string medal = pos == 1 ? "#ffd166" : pos == 2 ? "#d9dee6" : pos == 3 ? "#e3a06b" : "#ffffff88";
            var place = MakeText(line, $"<color={medal}>{pos}º</color>", Mathf.RoundToInt(48 * fs), Color.white);
            place.alignment = TextAnchor.MiddleCenter;
            Place(place.rectTransform, new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(110f, 100f), new Vector2(0f, 0.5f));

            string name = row.Value<string>("name") + (id == client.myId ? "  <color=#ffffff88>(você)</color>" : "") +
                          (left ? "  <color=#ffffff66>(saiu)</color>" : "");
            var nameText = MakeText(line, name, Mathf.RoundToInt(40 * fs), Color.white);
            nameText.rectTransform.anchorMin = new Vector2(0f, 0f);
            nameText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            nameText.rectTransform.offsetMin = new Vector2(140f, 0f);
            nameText.rectTransform.offsetMax = Vector2.zero;

            string quedas = deaths == 1 ? "1 queda" : $"{deaths} quedas";
            string detail = finished
                ? $"<color=#8be28b>Terminou</color>   {(acc >= 0f ? $"{acc * 100f:0.00}%" : "")}   ·   {quedas}"
                : $"<color=#ffffff88>{(quit ? "Desistiu" : "Não terminou")}</color>   {progress * 100f:0}% da fase   ·   {quedas}";
            var detailText = MakeText(line, detail, Mathf.RoundToInt(32 * fs), Color.white);
            detailText.alignment = TextAnchor.MiddleRight;
            detailText.rectTransform.anchorMin = new Vector2(0.4f, 0f);
            detailText.rectTransform.anchorMax = new Vector2(1f, 1f);
            detailText.rectTransform.offsetMin = Vector2.zero;
            detailText.rectTransform.offsetMax = new Vector2(-30f, 0f);
        }

        var close = MakeButton(box, "Fechar", 36, () => Destroy(resultsPanel));
        Place((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(-190f, 24f), new Vector2(300f, 86f));
        // "Jogar de novo": marca você como pronto para a próxima partida (a fase da sala continua escolhida ou já é a próxima da fila)
        var again = MakeButton(box, "Jogar de novo", 34, () =>
        {
            client.SetReady(true);
            Destroy(resultsPanel);
        }, light: true);
        Place((RectTransform)again.transform, new Vector2(0.5f, 0f), new Vector2(190f, 24f), new Vector2(340f, 86f));
        again.interactable = client.state == OnlineClient.State.InRoom && OnlineMatch.Instance.levelState == OnlineMatch.LevelState.Ready;
    }

    private void AddPlayerRow(OnlineClient.Player p)
    {
        bool isHost = p.id == client.hostId;
        Color roleColor = p.ready ? Green : isHost ? Gold : new Color(1f, 1f, 1f, 0.35f);
        var row = MakePanel(playerList, "Player " + p.id, new Color(roleColor.r, roleColor.g, roleColor.b, 0.1f)).rectTransform;
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;

        // faixa colorida na lateral: verde = pronto, dourado = anfitrião, cinza = esperando
        var stripe = PortUi.MakePanel(row, "Stripe", roleColor).rectTransform;
        stripe.anchorMin = new Vector2(0f, 0f);
        stripe.anchorMax = new Vector2(0f, 1f);
        stripe.pivot = new Vector2(0f, 0.5f);
        stripe.offsetMin = new Vector2(0f, 8f);
        stripe.offsetMax = new Vector2(7f, -8f);

        string name = ChatFilter.Clean(p.name) + (p.id == client.myId ? "  <color=" + Hex(Blue) + "><size=24>" + Loc.T("você") + "</size></color>" : "");
        var nameText = MakeText(row, name, 32, isHost ? Gold : Color.white);
        nameText.rectTransform.anchorMin = Vector2.zero;
        nameText.rectTransform.anchorMax = Vector2.one;
        nameText.rectTransform.offsetMin = new Vector2(30f, 0f);
        nameText.rectTransform.offsetMax = new Vector2(-420f, 0f);

        var tags = new List<string>();
        if (p.id == client.hostId)
        {
            tags.Add("<color=" + Hex(Gold) + ">" + Loc.T("Anfitrião") + "</color>");
        }
        else if (p.id == client.leaderId)
        {
            tags.Add("<color=" + Hex(Blue) + ">" + Loc.T("Líder") + "</color>");
        }
        tags.Add(p.ready ? "<color=" + Hex(Green) + ">" + Loc.T("Pronto") + "</color>" : "<color=#ffffff66>…</color>");
        var tagText = MakeText(row, string.Join("   ", tags), 26, Color.white);
        tagText.alignment = TextAnchor.MiddleRight;
        tagText.rectTransform.anchorMin = Vector2.zero;
        tagText.rectTransform.anchorMax = Vector2.one;
        tagText.rectTransform.offsetMin = new Vector2(0f, 0f);
        tagText.rectTransform.offsetMax = new Vector2(p.id == client.myId ? -30f : client.isHost ? (client.inGame ? -380f : -580f) : -200f, 0f);

        if (client.isHost && p.id != client.myId)
        {
            int id = p.id;
            var kick = Tint(MakeButton(row, "Remover", 28, () => client.Kick(id)), Danger);
            Place((RectTransform)kick.transform, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(170f, 54f), new Vector2(1f, 0.5f));
            // banir pede um segundo clique (3 s) para não banir sem querer
            bool armed = banArmedId == id && Time.unscaledTime < banArmedUntil;
            var ban = Tint(MakeButton(row, armed ? "Confirmar" : "Banir", 28, () =>
            {
                if (banArmedId == id && Time.unscaledTime < banArmedUntil)
                {
                    banArmedId = -1;
                    client.Ban(id);
                }
                else
                {
                    banArmedId = id;
                    banArmedUntil = Time.unscaledTime + 3f;
                    RefreshRoom();
                }
            }), Danger);
            Place((RectTransform)ban.transform, new Vector2(1f, 0.5f), new Vector2(-190f, 0f), new Vector2(170f, 54f), new Vector2(1f, 0.5f));
            if (!client.inGame)
            {
                // o líder das fases só escolhe e recusa fases: não remove, não bane, não muda modificadores nem começa a partida
                bool isLeaderRow = p.id == client.leaderId;
                var transfer = Tint(MakeButton(row, isLeaderRow ? "Tirar líder" : "Tornar líder", 22, () => client.SetLeader(isLeaderRow ? 0 : id)), Blue);
                Place((RectTransform)transfer.transform, new Vector2(1f, 0.5f), new Vector2(-380f, 0f), new Vector2(180f, 54f), new Vector2(1f, 0.5f));
            }
        }
        else if (!client.isHost && p.id != client.myId)
        {
            // denunciar também pede um segundo clique (3 s); o servidor registra o nome e as últimas mensagens do denunciado
            int id = p.id;
            bool armed = reportArmedId == id && Time.unscaledTime < reportArmedUntil;
            var report = Tint(MakeButton(row, armed ? "Confirmar" : "Denunciar", 26, () =>
            {
                if (reportArmedId == id && Time.unscaledTime < reportArmedUntil)
                {
                    reportArmedId = -1;
                    client.Report(id);
                }
                else
                {
                    reportArmedId = id;
                    reportArmedUntil = Time.unscaledTime + 3f;
                    RefreshRoom();
                }
            }), Orange);
            Place((RectTransform)report.transform, new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(180f, 50f), new Vector2(1f, 0.5f));
        }
    }

    private void AddSection(string title, Color color)
    {
        var t = MakeText(roomList, title, 30, color);
        t.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
    }

    private void AddRoomRow(OnlineClient.RoomInfo r)
    {
        Color accent = r.inGame ? Orange : Green;
        var row = MakePanel(roomList, "Room " + r.code, new Color(accent.r, accent.g, accent.b, 0.08f)).rectTransform;
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 116f;

        // faixa colorida na lateral: verde = esperando jogadores, laranja = em partida
        var stripe = PortUi.MakePanel(row, "Stripe", accent).rectTransform;
        stripe.anchorMin = new Vector2(0f, 0f);
        stripe.anchorMax = new Vector2(0f, 1f);
        stripe.pivot = new Vector2(0f, 0.5f);
        stripe.offsetMin = new Vector2(0f, 10f);
        stripe.offsetMax = new Vector2(8f, -10f);

        // nome da sala e fase
        var title = MakeText(row, r.name + (r.locked ? "  <color=" + Hex(Gold) + "><size=24>" + Loc.T("senha") + "</size></color>" : ""), 38, Color.white);
        title.alignment = TextAnchor.LowerLeft;
        title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.offsetMin = new Vector2(32f, 0f);
        title.rectTransform.offsetMax = new Vector2(-560f, -8f);
        var level = MakeText(row, string.IsNullOrEmpty(r.level)
            ? "<color=#ffffff55>" + Loc.T("Sem fase") + "</color>"
            : "<color=" + Hex(Blue) + ">" + r.level + "</color>", 28, Muted);
        level.alignment = TextAnchor.UpperLeft;
        level.horizontalOverflow = HorizontalWrapMode.Wrap;
        level.verticalOverflow = VerticalWrapMode.Truncate;
        level.rectTransform.anchorMin = new Vector2(0f, 0f);
        level.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        level.rectTransform.offsetMin = new Vector2(32f, 8f);
        level.rectTransform.offsetMax = new Vector2(-560f, -4f);

        // ocupação (bolinhas) e região
        var seats = new System.Text.StringBuilder();
        for (int i = 0; i < r.maxPlayers; i++)
        {
            seats.Append(i < r.players ? "<color=" + Hex(accent) + ">●</color>" : "<color=#ffffff30>●</color>");
        }
        var occupancy = MakeText(row, seats + $"  <size=26><b>{r.players}</b>/{r.maxPlayers}</size>", 34, Color.white);
        occupancy.alignment = TextAnchor.LowerCenter;
        Place(occupancy.rectTransform, new Vector2(1f, 0.5f), new Vector2(-280f, 4f), new Vector2(260f, 56f), new Vector2(1f, 0f));
        var region = MakeText(row, RegionLabel(r.region), 24, Muted);
        region.alignment = TextAnchor.UpperCenter;
        Place(region.rectTransform, new Vector2(1f, 0.5f), new Vector2(-280f, -2f), new Vector2(260f, 40f), new Vector2(1f, 1f));

        // partida em andamento: entra assistindo (o servidor marca como espectador até a partida acabar)
        bool canJoin = r.inGame || r.players < r.maxPlayers;
        string code = r.code;
        bool locked = r.locked;
        var join = Tint(MakeButton(row, r.inGame ? "Assistir" : canJoin ? "Entrar" : "Cheia", 38, () => JoinRoom(code, locked), light: canJoin),
            r.inGame ? Orange : Green, canJoin);
        Place((RectTransform)join.transform, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(270f, 88f), new Vector2(1f, 0.5f));
        join.interactable = canJoin;
    }

    private void OnBack()
    {
        if (suggestView != null && suggestView.activeSelf)
        {
            suggestView.SetActive(false);
            return;
        }
        if (optionsView != null && optionsView.activeSelf)
        {
            optionsView.SetActive(false);
            return;
        }
        if (regionMenu.activeSelf)
        {
            regionMenu.SetActive(false);
            return;
        }
        if (levelPicker != null && levelPicker.activeSelf)
        {
            levelPicker.SetActive(false);
            return;
        }
        if (resultsPanel != null)
        {
            Destroy(resultsPanel);
            return;
        }
        // sair da tela não tira da sala: dá para voltar ao CLS e reabrir pelo menu de pausa
        SetOpen(false);
    }

    /// <summary>Botão "voltar" / Esc.</summary>
    public static void Back()
    {
        if (instance != null)
        {
            instance.OnBack();
        }
    }

    private void ToggleMenu(GameObject menu)
    {
        menu.SetActive(!menu.activeSelf);
        menu.transform.SetAsLastSibling();
    }

    private void ShowToast(string message)
    {
        if (toast == null || string.IsNullOrEmpty(message))
        {
            return;
        }
        SetText(toastText, message);
        toast.SetActive(true);
        toast.transform.SetAsLastSibling();
        toastUntil = Time.unscaledTime + 4f;
    }

    private void SetListStatus(string s)
    {
        SetText(roomListStatus, s ?? "");
        roomListStatus.gameObject.SetActive(!string.IsNullOrEmpty(s));
    }

    // ------------------------------------------------------------------ escolha de fase (anfitrião)

    private GameObject levelPicker;
    private RectTransform levelPickerList;
    private InputField levelPickerSearch;

    private void ShowLevelPicker(bool forQueue, bool forSuggest = false)
    {
        // anfitrião e líder escolhem; qualquer jogador (que não esteja só assistindo) sugere
        if (forSuggest ? (client.state != OnlineClient.State.InRoom || client.isSpectator) : !client.canPick)
        {
            return;
        }
        if (levelPicker == null)
        {
            BuildLevelPicker();
        }
        pickingForQueue = forQueue;
        pickingForSuggest = forSuggest;
        SetText(levelPickerTitle, forSuggest ? "Sugerir uma fase" : forQueue ? "Adicionar à fila" : "Escolher fase");
        levelPicker.SetActive(true);
        levelPicker.transform.SetAsLastSibling();
        levelPickerSearch.text = "";
        FillLevelPicker("");
        if (scnCLS.instance != null)
        {
            StartCoroutine(IndexThenFillPicker());
        }
    }

    // com a tela inicial do seletor aberta o jogo ainda não leu as pastas: lê (fases locais e da oficina) e atualiza a lista
    private IEnumerator IndexThenFillPicker()
    {
        yield return scnCLS.instance.EnsureLevelsIndexed();
        if (levelPicker != null && levelPicker.activeSelf)
        {
            FillLevelPicker(levelPickerSearch.text);
        }
    }

    private int pickerFilter; // 0 = todas, 1 = locais, 2 = da oficina
    private Button[] pickerChips;
    private Text pickerCount;
    private int pickerGen;
    private const int MaxPickerRows = 300;
    private static readonly Dictionary<string, Texture2D> ThumbCache = new Dictionary<string, Texture2D>();

    private void BuildLevelPicker()
    {
        levelPicker = new GameObject("LevelPicker", typeof(RectTransform), typeof(Image), typeof(Button));
        levelPicker.transform.SetParent(panel.transform, false);
        Stretch((RectTransform)levelPicker.transform);
        levelPicker.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        levelPicker.GetComponent<Button>().onClick.AddListener(() => levelPicker.SetActive(false));

        // caixa opaca: a de pedra das outras telas é translúcida e deixava a sala aparecer por trás da lista
        var box = PortUi.MakePanel(levelPicker.transform, "PickerBox", new Color(0.07f, 0.065f, 0.1f, 0.98f)).rectTransform;
        box.anchorMin = new Vector2(0.5f, 0.5f);
        box.anchorMax = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(1300f, 800f);
        box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // toques na caixa não fecham

        var title = levelPickerTitle = MakeText(box, "Escolher fase", 44, Color.white);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -20f), new Vector2(420f, 80f));
        pickerCount = MakeText(box, "", 28, Muted);
        Place(pickerCount.rectTransform, new Vector2(0f, 1f), new Vector2(470f, -20f), new Vector2(380f, 80f));
        // as placas de pedra têm proporção fixa (comprida ~5,6:1, curta ~3,9:1): botões com esse formato ficam com o texto no lugar
        var community = Tint(MakeButton(box, "Da comunidade (ADOFAI.gg / TUF)", 26, PickCommunityLevel, light: true), Orange);
        Place((RectTransform)community.transform, new Vector2(1f, 1f), new Vector2(-30f, -16f), new Vector2(540f, 96f));

        // busca à esquerda; filtros (todas / locais / da oficina) à direita
        levelPickerSearch = MakeInputField(box, "Buscar nas minhas fases", 30f, 34);
        var srt = (RectTransform)levelPickerSearch.transform;
        srt.anchorMin = new Vector2(0f, 1f);
        srt.anchorMax = new Vector2(1f, 1f);
        srt.pivot = new Vector2(0.5f, 1f);
        srt.offsetMin = new Vector2(30f, -200f);
        srt.offsetMax = new Vector2(-30f - 3 * 196f, -116f);
        levelPickerSearch.onValueChanged.AddListener(FillLevelPicker);
        string[] chipNames = { "Todas", "Locais", "Oficina" };
        pickerChips = new Button[3];
        for (int k = 0; k < 3; k++)
        {
            int filter = k;
            var chip = Tint(MakeButton(box, chipNames[k], 26, () =>
            {
                pickerFilter = filter;
                FillLevelPicker(levelPickerSearch.text);
            }), Blue);
            Place((RectTransform)chip.transform, new Vector2(1f, 1f), new Vector2(-30f - (2 - k) * 196f, -134f), new Vector2(188f, 48f), new Vector2(1f, 1f));
            pickerChips[k] = chip;
        }

        var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
        scrollGo.transform.SetParent(box, false);
        var scrt = (RectTransform)scrollGo.transform;
        Stretch(scrt);
        scrt.offsetMin = new Vector2(30f, 30f);
        scrt.offsetMax = new Vector2(-30f, -220f);
        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 60f;
        var viewport = NewRect("Viewport", scrollGo.transform);
        Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);
        scroll.viewport = viewport;
        levelPickerList = NewRect("Content", viewport);
        levelPickerList.anchorMin = new Vector2(0f, 1f);
        levelPickerList.anchorMax = new Vector2(1f, 1f);
        levelPickerList.pivot = new Vector2(0.5f, 1f);
        levelPickerList.sizeDelta = Vector2.zero;
        var vlg = levelPickerList.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 10f;
        vlg.childControlHeight = true;
        vlg.childControlWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;
        levelPickerList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = levelPickerList;
    }

    private static string PickerIconFile(ADOFAI.LevelDataCLS lv)
    {
        try
        {
            return !string.IsNullOrEmpty(lv.previewIcon) ? lv.previewIcon : lv.previewImage;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void FillLevelPicker(string search)
    {
        ClearChildren(levelPickerList);
        pickerGen++;
        var cls = scnCLS.instance;
        var levels = cls != null ? cls.GetLocalLevels() : new List<KeyValuePair<string, ADOFAI.LevelDataCLS>>();
        search = (search ?? "").Trim();
        var thumbs = new List<KeyValuePair<RawImage, string>>();
        int matching = 0, drawn = 0;
        string lastLetter = null;
        foreach (var item in levels.OrderBy(l => StripTags(l.Value.title), StringComparer.CurrentCultureIgnoreCase))
        {
            var lv = item.Value;
            bool workshop = ulong.TryParse(item.Key, out _); // as fases da oficina têm o número do item como chave
            if ((pickerFilter == 1 && workshop) || (pickerFilter == 2 && !workshop))
            {
                continue;
            }
            string title = StripTags(lv.title);
            string artist = StripTags(lv.artist);
            string author = StripTags(lv.author);
            if (search.Length > 0 && (title + " " + artist + " " + author).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }
            matching++;
            if (drawn >= MaxPickerRows)
            {
                continue; // lista enorme: a busca e os filtros chegam no resto
            }
            drawn++;
            if (search.Length == 0)
            {
                string letter = title.Length > 0 && char.IsLetter(title[0]) ? char.ToUpperInvariant(title[0]).ToString() : "#";
                if (letter != lastLetter)
                {
                    lastLetter = letter;
                    var head = MakeText(levelPickerList, letter, 28, Muted);
                    head.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
                }
            }
            string hash = lv.Hash;
            // botão simples: o de pedra do jogo tem formato fixo e não serve para uma linha larga
            var row = PortUi.MakeButton(levelPickerList, "", 0, () =>
            {
                levelPicker.SetActive(false);
                StartCoroutine(PickLocalLevel(hash, title, artist, author, pickingForQueue, pickingForSuggest));
            });
            row.GetComponent<Image>().color = Card;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 108f;

            // arte da fase (ícone ou imagem de prévia da pasta dela), carregada aos poucos; antes disso, a cor da fase
            var thumbGo = new GameObject("Thumb", typeof(RectTransform), typeof(RawImage));
            thumbGo.transform.SetParent(row.transform, false);
            Place((RectTransform)thumbGo.transform, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(84f, 84f), new Vector2(0f, 0.5f));
            var raw = thumbGo.GetComponent<RawImage>();
            raw.raycastTarget = false;
            Color tint = Color.black;
            try
            {
                tint = lv.previewIconColor;
            }
            catch (Exception)
            {
            }
            raw.color = Color.Lerp(new Color(tint.r, tint.g, tint.b, 1f), new Color(0.25f, 0.25f, 0.3f, 1f), 0.45f);
            string dir = cls != null ? cls.GetLevelDir(item.Key) : null;
            string file = PickerIconFile(lv);
            if (!string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(file))
            {
                thumbs.Add(new KeyValuePair<RawImage, string>(raw, System.IO.Path.Combine(dir, file)));
            }

            string sub = artist + (author.Length > 0 ? (artist.Length > 0 ? "  ·  " : "") + "por " + author : "");
            // duas linhas separadas: título em cima, artista e autor embaixo
            var t = MakeText(row.transform, title, 34, Color.white);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(116f, 54f);
            t.rectTransform.offsetMax = new Vector2(-190f, -4f);
            var subText = MakeText(row.transform, sub, 26, new Color(1f, 1f, 1f, 0.55f));
            subText.horizontalOverflow = HorizontalWrapMode.Wrap;
            subText.verticalOverflow = VerticalWrapMode.Truncate;
            Stretch(subText.rectTransform);
            subText.rectTransform.offsetMin = new Vector2(116f, 4f);
            subText.rectTransform.offsetMax = new Vector2(-190f, -56f);

            var badge = MakeText(row.transform, workshop ? "Oficina" : "Local", 24, workshop ? new Color(0.5f, 0.7f, 1f, 1f) : new Color(1f, 1f, 1f, 0.55f));
            badge.alignment = TextAnchor.MiddleRight;
            Place(badge.rectTransform, new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(160f, 40f), new Vector2(1f, 0.5f));
        }
        if (drawn == 0)
        {
            var empty = MakeText(levelPickerList, levels.Count == 0
                ? "Você ainda não tem fases. Escolha uma da comunidade."
                : "Nenhuma fase encontrada.", 32, Muted);
            empty.alignment = TextAnchor.MiddleCenter;
            empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
        }
        SetText(pickerCount, levels.Count == 0 ? "" : matching + " de " + levels.Count + " fases");
        for (int k = 0; k < pickerChips.Length; k++)
        {
            SetSelected(pickerChips[k], k == pickerFilter, DarkTile);
        }
        if (thumbs.Count > 0)
        {
            StartCoroutine(LoadPickerThumbs(thumbs, pickerGen));
        }
    }

    // lê as imagens uma de cada vez e guarda uma versão pequena (quadrada, cortada no centro): fases têm imagens grandes
    private IEnumerator LoadPickerThumbs(List<KeyValuePair<RawImage, string>> jobs, int gen)
    {
        foreach (var job in jobs)
        {
            if (gen != pickerGen || levelPicker == null || !levelPicker.activeSelf)
            {
                yield break;
            }
            Texture2D tex;
            if (!ThumbCache.TryGetValue(job.Value, out tex))
            {
                tex = null;
                if (System.IO.File.Exists(job.Value))
                {
                    using (var req = UnityEngine.Networking.UnityWebRequestTexture.GetTexture(new Uri(job.Value).AbsoluteUri, true))
                    {
                        yield return req.SendWebRequest();
                        if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                        {
                            var src = UnityEngine.Networking.DownloadHandlerTexture.GetContent(req);
                            tex = Thumbnail(src, 160);
                            Destroy(src);
                        }
                    }
                }
                ThumbCache[job.Value] = tex; // null = sem imagem utilizável: não tenta de novo
            }
            if (tex != null && job.Key != null)
            {
                job.Key.texture = tex;
                job.Key.color = Color.white;
            }
        }
    }

    private static Texture2D Thumbnail(Texture2D src, int size)
    {
        var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
        float aspect = (float)src.width / Mathf.Max(1, src.height);
        var scale = aspect > 1f ? new Vector2(1f / aspect, 1f) : new Vector2(1f, aspect);
        var offset = new Vector2((1f - scale.x) / 2f, (1f - scale.y) / 2f);
        Graphics.Blit(src, rt, scale, offset);
        var previous = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
        tex.Apply(false, true);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        return tex;
    }

    // fase que o anfitrião já tem: procura o link no ADOFAI.gg/TUF para quem não tiver poder baixar
    private IEnumerator PickLocalLevel(string hash, string title, string artist, string author, bool forQueue, bool forSuggest)
    {
        ShowToast("Procurando a fase no ADOFAI.gg e no TUF…");
        string url = null, key = null;
        yield return LevelBrowser.FindDownload(title, artist, author, (u, k) =>
        {
            url = u;
            key = k;
        });
        var level = new Newtonsoft.Json.Linq.JObject
        {
            ["source"] = "local",
            ["hash"] = hash,
            ["title"] = title,
            ["artist"] = artist,
            ["author"] = author,
        };
        bool shared = false;
        if (url == null)
        {
            // fora das fontes: envia a fase para o servidor da sala, automaticamente
            ShowToast("Fase fora do ADOFAI.gg/TUF: enviando para a sala…");
            yield return OnlineMatch.Instance.ShareLevel(hash, ShowToast, (u, k) =>
            {
                url = u;
                key = k;
                shared = u != null;
            });
        }
        if (url != null)
        {
            level["url"] = url;
            level["key"] = key;
            ShowToast(shared ? "Fase enviada para a sala: quem não tiver vai baixar automaticamente." : "Fase encontrada: quem não tiver vai baixar automaticamente.");
        }
        else
        {
            ShowToast("Não deu para enviar a fase: só quem já tem poderá jogar.");
        }
        if (forSuggest ? client.state == OnlineClient.State.InRoom : client.canPick)
        {
            ApplyPickedLevel(level, forQueue, forSuggest);
        }
    }

    // fase escolhida pelo anfitrião: vira a fase da sala ou entra no fim da fila
    private void ApplyPickedLevel(Newtonsoft.Json.Linq.JObject level, bool forQueue, bool forSuggest = false)
    {
        if (forSuggest)
        {
            client.Suggest(level);
            ShowToast("Fase sugerida.");
        }
        else if (!forQueue)
        {
            client.SetLevel(level);
        }
        else if (client.AddToQueue(level))
        {
            ShowToast("Fase adicionada à fila.");
        }
        else
        {
            ShowToast("Fila cheia (máx. 8).");
        }
    }

    private void RefreshQueue()
    {
        bool host = client.canPick;
        queueAddButton.gameObject.SetActive(host);
        queueClearButton.gameObject.SetActive(host && client.queue.Count > 0);
        var names = new List<string>();
        foreach (var item in client.queue)
        {
            names.Add(StripTags(item.Value<string>("title") ?? "?"));
        }
        SetText(queueText, names.Count == 0
            ? (host ? "Fila vazia" : "")
            : "Fila: " + string.Join(" · ", names.Select((n, i) => (i + 1) + ". " + n)));
    }

    // ------------------------------------------------------------------ opções (idioma, servidores, atualizações)

    private void BuildOptions()
    {
        optionsView = new GameObject("Options", typeof(RectTransform), typeof(Image), typeof(Button));
        optionsView.transform.SetParent(panel.transform, false);
        Stretch((RectTransform)optionsView.transform);
        optionsView.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        optionsView.GetComponent<Button>().onClick.AddListener(() => optionsView.SetActive(false));

        var box = PortUi.MakePanel(optionsView.transform, "OptionsBox", new Color(0.09f, 0.08f, 0.13f, 0.99f)).rectTransform;
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // toques na caixa não fecham

        var title = MakeText(box, "Opções", 50, Color.white);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -22f), new Vector2(600f, 80f));
        var titleBar = PortUi.MakePanel(box, "AccentBar", Purple).rectTransform;
        Place(titleBar, new Vector2(0f, 1f), new Vector2(54f, -100f), new Vector2(150f, 8f), new Vector2(0f, 1f));

        float y = -128f;
        if (OnlineOptions.CanEditServers)
        {
            Label(box, "Servidor principal", ref y, 30f);
            primaryField = MakeInputField(box, "https://…", 30f, 30);
            Row((RectTransform)primaryField.transform, ref y, 56f);
            if (OnlineOptions.HasFallbackServer)
            {
                Label(box, "Servidor de reserva", ref y, 30f);
                fallbackField = MakeInputField(box, "https://…", 30f, 30);
                Row((RectTransform)fallbackField.transform, ref y, 56f);
            }
            var hint = MakeText(box, "Todos da sala precisam usar o mesmo servidor.", 24, Muted);
            Row(hint.rectTransform, ref y, 30f);
        }

        // o resto das opções são botões, em duas colunas
        var cells = new List<Button>();
        languageButton = Tint(MakeButton(box, "…", 30, CycleLanguage), Blue); // o texto vem de RefreshOptionsLabels
        cells.Add(languageButton);
        if (OnlineOptions.HasUpdateCheck)
        {
            updatesButton = Tint(MakeButton(box, "…", 30, ToggleUpdates), Green);
            cells.Add(updatesButton);
        }
        filterButton = Tint(MakeButton(box, "…", 30, ToggleFilter), Green);
        cells.Add(filterButton);
        joinSoundButton = Tint(MakeButton(box, "…", 30, ToggleJoinSound), Green);
        cells.Add(joinSoundButton);
        ghostOpacityButton = Tint(MakeButton(box, "…", 30, CycleGhostOpacity), Purple);
        cells.Add(ghostOpacityButton);
        ghostNamesButton = Tint(MakeButton(box, "…", 30, ToggleGhostNames), Green);
        cells.Add(ghostNamesButton);
        if (OnlineOptions.HasGameplayOptions)
        {
            hideLevelNameButton = Tint(MakeButton(box, "…", 30, () => { OnlineOptions.HideLevelName = !OnlineOptions.HideLevelName; RefreshOptionsLabels(); }), Orange);
            cells.Add(hideLevelNameButton);
            hideHitTextButton = Tint(MakeButton(box, "…", 30, () => { OnlineOptions.HideHitText = !OnlineOptions.HideHitText; RefreshOptionsLabels(); }), Orange);
            cells.Add(hideHitTextButton);
        }
        if (OnlineOptions.CanEditServers)
        {
            resetServersButton = Tint(MakeButton(box, "Servidores padrão", 30, ResetServersClicked), Danger);
            cells.Add(resetServersButton);
        }
        float pitch = cells.Count > 8 ? 78f : 92f;
        for (int i = 0; i < cells.Count; i++)
        {
            Place((RectTransform)cells[i].transform, new Vector2(0f, 1f), new Vector2(50f + (i % 2) * 510f, y - (i / 2) * pitch), new Vector2(490f, pitch - 12f), new Vector2(0f, 1f));
        }
        y -= ((cells.Count + 1) / 2) * pitch;

        box.sizeDelta = new Vector2(1100f, -y + 150f);
        var save = Tint(MakeButton(box, "Salvar e fechar", 38, SaveOptions, light: true), Green);
        Place((RectTransform)save.transform, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(500f, 92f), new Vector2(0.5f, 0f));
        optionsView.SetActive(false);
    }

    private void ShowOptions()
    {
        if (client.state == OnlineClient.State.InRoom || optionsView == null)
        {
            return;
        }
        if (primaryField != null)
        {
            primaryField.text = OnlineOptions.PrimaryServer;
        }
        if (fallbackField != null)
        {
            fallbackField.text = OnlineOptions.FallbackServer;
        }
        RefreshOptionsLabels();
        optionsView.SetActive(true);
        optionsView.transform.SetAsLastSibling();
        // com muitas opções a caixa pode ficar mais alta que a tela: encolhe para caber
        Canvas.ForceUpdateCanvases();
        var optionsBox = (RectTransform)optionsView.transform.Find("OptionsBox");
        if (optionsBox != null && optionsBox.rect.height > 0f)
        {
            float fit = Mathf.Min(1f, (((RectTransform)optionsView.transform).rect.height - 24f) / optionsBox.rect.height);
            optionsBox.localScale = new Vector3(fit, fit, 1f);
        }
        ClearFocus();
    }

    private static string LanguageName(string code)
    {
        // cada idioma aparece no próprio nome (não passam pela tradução)
        return code == "en" ? "English" : code == "pt" ? "Português" : code == "ko" ? "한국어" : code == "auto" ? "Automático" : Loc.PackName(code);
    }

    private void RefreshOptionsLabels()
    {
        SetText(languageButton.GetComponentInChildren<Text>(), "Idioma: " + LanguageName(OnlineOptions.Language));
        if (ghostOpacityButton != null)
        {
            int p = OnlineOptions.GhostOpacity;
            SetText(ghostOpacityButton.GetComponentInChildren<Text>(), "Fantasmas: " + (p == 0 ? "ocultos" : p + "%"));
        }
        if (ghostNamesButton != null)
        {
            SetText(ghostNamesButton.GetComponentInChildren<Text>(), "Nomes dos fantasmas: " + (OnlineOptions.GhostNames ? "Sim" : "Não"));
            SetSelected(ghostNamesButton, OnlineOptions.GhostNames, DarkTile);
        }
        if (hideLevelNameButton != null)
        {
            SetText(hideLevelNameButton.GetComponentInChildren<Text>(), "Ocultar nome da fase: " + (OnlineOptions.HideLevelName ? "Sim" : "Não"));
            SetSelected(hideLevelNameButton, OnlineOptions.HideLevelName, DarkTile);
        }
        if (hideHitTextButton != null)
        {
            SetText(hideHitTextButton.GetComponentInChildren<Text>(), "Ocultar julgamentos: " + (OnlineOptions.HideHitText ? "Sim" : "Não"));
            SetSelected(hideHitTextButton, OnlineOptions.HideHitText, DarkTile);
        }
        if (filterButton != null)
        {
            SetText(filterButton.GetComponentInChildren<Text>(), "Filtro do chat: " + (OnlineOptions.ChatFilter ? "Sim" : "Não"));
            SetSelected(filterButton, OnlineOptions.ChatFilter, DarkTile);
        }
        if (joinSoundButton != null)
        {
            SetText(joinSoundButton.GetComponentInChildren<Text>(), "Som ao entrar: " + (OnlineOptions.JoinSound ? "Sim" : "Não"));
            SetSelected(joinSoundButton, OnlineOptions.JoinSound, DarkTile);
        }
        if (updatesButton != null)
        {
            SetText(updatesButton.GetComponentInChildren<Text>(),
                "Atualizações do mod: " + (OnlineOptions.CheckForUpdates ? "Sim" : "Não"));
            SetSelected(updatesButton, OnlineOptions.CheckForUpdates, DarkTile);
        }
    }

    private void CycleLanguage()
    {
        int i = Array.IndexOf(OnlineOptions.Languages, OnlineOptions.Language);
        OnlineOptions.Language = OnlineOptions.Languages[(i + 1) % OnlineOptions.Languages.Length];
        RefreshOptionsLabels();
    }

    private void CycleGhostOpacity()
    {
        int[] steps = OnlineOptions.GhostOpacitySteps;
        int i = Array.IndexOf(steps, OnlineOptions.GhostOpacity);
        OnlineOptions.GhostOpacity = steps[(i + 1) % steps.Length];
        RefreshOptionsLabels();
    }

    private void ToggleGhostNames()
    {
        OnlineOptions.GhostNames = !OnlineOptions.GhostNames;
        RefreshOptionsLabels();
    }

    private void ToggleJoinSound()
    {
        OnlineOptions.JoinSound = !OnlineOptions.JoinSound;
        if (OnlineOptions.JoinSound)
        {
            OnlineSound.Ding(); // mostra como é o som
        }
        RefreshOptionsLabels();
    }

    private void ToggleFilter()
    {
        OnlineOptions.ChatFilter = !OnlineOptions.ChatFilter;
        RefreshOptionsLabels();
    }

    private void ToggleUpdates()
    {
        OnlineOptions.CheckForUpdates = !OnlineOptions.CheckForUpdates;
        RefreshOptionsLabels();
    }

    private void ResetServersClicked()
    {
        if (primaryField != null)
        {
            primaryField.text = OnlineOptions.DefaultPrimary;
        }
        if (fallbackField != null)
        {
            fallbackField.text = OnlineOptions.DefaultFallback;
        }
    }

    private void SaveOptions()
    {
        string p = primaryField != null ? primaryField.text.Trim().TrimEnd('/') : null;
        string fb = fallbackField != null ? fallbackField.text.Trim().TrimEnd('/') : null;
        if ((p != null && !OnlineOptions.IsValidServer(p)) || (fb != null && !OnlineOptions.IsValidServer(fb)))
        {
            ShowToast("Endereço inválido: use https://…");
            return;
        }
        bool changed = false;
        if (p != null && p != OnlineOptions.PrimaryServer)
        {
            OnlineOptions.PrimaryServer = p;
            changed = true;
        }
        if (fb != null && fb != OnlineOptions.FallbackServer)
        {
            OnlineOptions.FallbackServer = fb;
            changed = true;
        }
        optionsView.SetActive(false);
        if (changed)
        {
            OnlineClient.ResetActiveServer();
            ShowToast("Servidor salvo. Atualizando as salas…");
            StartCoroutine(Connect());
        }
    }

    // ------------------------------------------------------------------ teclado (e botões de controle)
    // Tab / Shift+Tab percorrem os itens; as setas vão ao item mais próximo na direção; Enter, Espaço ou o botão A
    // acionam; Esc ou o botão B voltam. O item marcado ganha um contorno.

    private Transform NavRoot()
    {
        if (optionsView != null && optionsView.activeSelf)
        {
            return optionsView.transform;
        }
        if (suggestView != null && suggestView.activeSelf)
        {
            return suggestView.transform;
        }
        if (levelPicker != null && levelPicker.activeSelf)
        {
            return levelPicker.transform;
        }
        if (resultsPanel != null)
        {
            return resultsPanel.transform;
        }
        return panel.transform;
    }

    private List<Selectable> NavTargets()
    {
        var list = new List<Selectable>();
        foreach (var s in NavRoot().GetComponentsInChildren<Selectable>(false))
        {
            if (s == null || !s.interactable || !s.gameObject.activeInHierarchy || s is Scrollbar)
            {
                continue;
            }
            if (s.gameObject == optionsView || s.gameObject == levelPicker || s.gameObject == suggestView)
            {
                continue; // o fundo escuro que fecha a janela ao tocar não é um item
            }
            if (s.transition == Selectable.Transition.None && !(s is InputField))
            {
                continue; // fundos que só fecham a janela ao tocar
            }
            list.Add(s);
        }
        return list;
    }

    private static Vector2 CenterOf(Selectable s)
    {
        var rt = (RectTransform)s.transform;
        return (Vector2)rt.TransformPoint(rt.rect.center);
    }

    private static float ReadingOrder(Selectable s)
    {
        Vector2 c = CenterOf(s);
        return -Mathf.Round(c.y / 60f) * 100000f + c.x; // de cima para baixo, da esquerda para a direita
    }

    private void ClearFocus()
    {
        if (focus != null && focus.targetGraphic != null)
        {
            var o = focus.targetGraphic.GetComponent<Outline>();
            if (o != null)
            {
                Destroy(o);
            }
        }
        focus = null;
    }

    private void SetFocus(Selectable next)
    {
        ClearFocus();
        focus = next;
        if (next.targetGraphic != null)
        {
            var o = next.targetGraphic.GetComponent<Outline>() ?? next.targetGraphic.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(1f, 0.85f, 0.4f, 1f);
            o.effectDistance = new Vector2(4f, -4f);
        }
        // dentro de uma lista com rolagem, traz o item para a vista
        var sr = next.GetComponentInParent<ScrollRect>();
        var canvas = next.GetComponentInParent<Canvas>();
        if (sr != null && sr.content != null && canvas != null && next.transform.IsChildOf(sr.content))
        {
            Canvas.ForceUpdateCanvases();
            var viewport = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
            var item = new Vector3[4];
            var view = new Vector3[4];
            ((RectTransform)next.transform).GetWorldCorners(item);
            viewport.GetWorldCorners(view);
            float over = 0f;
            if (item[1].y > view[1].y)
            {
                over = item[1].y - view[1].y;
            }
            else if (item[0].y < view[0].y)
            {
                over = item[0].y - view[0].y;
            }
            if (over != 0f)
            {
                sr.content.anchoredPosition -= new Vector2(0f, over / canvas.scaleFactor);
            }
        }
    }

    private void Navigate(int tab, Vector2 dir)
    {
        var targets = NavTargets();
        if (targets.Count == 0)
        {
            return;
        }
        Selectable current = focus != null && targets.Contains(focus) ? focus : null;
        Selectable next = null;
        if (current == null)
        {
            next = targets.OrderBy(ReadingOrder).First();
        }
        else if (tab != 0)
        {
            var ordered = targets.OrderBy(ReadingOrder).ToList();
            int i = ordered.IndexOf(current);
            next = ordered[(i + tab + ordered.Count) % ordered.Count];
        }
        else
        {
            Vector2 c = CenterOf(current);
            float best = float.MaxValue;
            foreach (var t in targets)
            {
                if (t == current)
                {
                    continue;
                }
                Vector2 d = CenterOf(t) - c;
                float along = Vector2.Dot(d, dir);
                if (along <= 1f)
                {
                    continue;
                }
                float across = Mathf.Abs(Vector2.Dot(d, new Vector2(-dir.y, dir.x)));
                float score = along + across * 2.5f;
                if (score < best)
                {
                    best = score;
                    next = t;
                }
            }
            if (next == null)
            {
                return;
            }
        }
        SetFocus(next);
    }

    private void HandleKeyboard()
    {
        if (focus != null && (!focus.gameObject.activeInHierarchy || !NavTargets().Contains(focus)))
        {
            ClearFocus();
        }
        var es = EventSystem.current;
        bool typing = false;
        if (es != null && es.currentSelectedGameObject != null)
        {
            var field = es.currentSelectedGameObject.GetComponent<InputField>();
            typing = field != null && field.isFocused;
        }
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            if (typing)
            {
                es.SetSelectedGameObject(null); // sai da digitação
            }
            Navigate(shift ? -1 : 1, Vector2.zero);
            return;
        }
        if (typing)
        {
            return;
        }
        if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            Navigate(0, Vector2.down);
        }
        else if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            Navigate(0, Vector2.up);
        }
        else if (Input.GetKeyDown(KeyCode.RightArrow))
        {
            Navigate(0, Vector2.right);
        }
        else if (Input.GetKeyDown(KeyCode.LeftArrow))
        {
            Navigate(0, Vector2.left);
        }
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.JoystickButton0))
        {
            if (focus is InputField input)
            {
                input.ActivateInputField();
            }
            else if (focus is Button button)
            {
                button.onClick.Invoke();
            }
        }
        else if (Input.GetKeyDown(KeyCode.JoystickButton1))
        {
            OnBack();
        }
    }

    private void ToggleImmortal()
    {
        if (client.isHost && !client.inGame)
        {
            client.SetMods(!client.modImmortal, client.modSpeed);
        }
    }

    private void CycleSpeed()
    {
        if (!client.isHost || client.inGame)
        {
            return;
        }
        int i = Array.FindIndex(SpeedSteps, v => Mathf.Abs(v - client.modSpeed) < 0.001f);
        client.SetMods(client.modImmortal, SpeedSteps[(i + 1) % SpeedSteps.Length]);
    }

    private static string SpeedLabel(float speed) => speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";

    private void RefreshMods()
    {
        bool host = client.isHost && !client.inGame;
        immortalButton.gameObject.SetActive(host);
        speedButton.gameObject.SetActive(host);
        modsText.gameObject.SetActive(!host);
        if (host)
        {
            SetText(immortalButton.GetComponentInChildren<Text>(), client.modImmortal ? "Imortal: sim" : "Imortal: não");
            SetSelected(immortalButton, client.modImmortal, DarkTile);
            SetText(speedButton.GetComponentInChildren<Text>(), "Velocidade " + SpeedLabel(client.modSpeed));
            SetSelected(speedButton, Mathf.Abs(client.modSpeed - 1f) > 0.001f, DarkTile);
        }
        else
        {
            var parts = new List<string>();
            if (client.modImmortal)
            {
                parts.Add("Imortal");
            }
            if (Mathf.Abs(client.modSpeed - 1f) > 0.001f)
            {
                parts.Add("Velocidade " + SpeedLabel(client.modSpeed));
            }
            SetText(modsText, parts.Count == 0 ? "Sem modificadores" : "Modificadores: " + string.Join(" · ", parts));
        }
    }

    private void PickCommunityLevel()
    {
        bool forQueue = pickingForQueue;
        bool forSuggest = pickingForSuggest;
        levelPicker.SetActive(false);
        SetOpen(false);
        LevelBrowser.PickForOnline((url, key, title, artist, author) =>
        {
            if (url != null && (forSuggest ? client.state == OnlineClient.State.InRoom : client.canPick))
            {
                ApplyPickedLevel(new Newtonsoft.Json.Linq.JObject
                {
                    ["source"] = "url",
                    ["url"] = url,
                    ["key"] = key,
                    ["title"] = title,
                    ["artist"] = artist ?? "",
                    ["author"] = author ?? "", // para quem já tem a fase achar a própria cópia e não baixar de novo
                }, forQueue, forSuggest);
            }
            Open();
        });
    }

    // ------------------------------------------------------------------ estilo do jogo
    // Esta tela usa a arte de pedra do jogo: os nomes abaixo escondem os do PortUi (botões e colunas de pedra).

    private static Button MakeButton(Transform parent, string label, int size, Action onClick, bool light = false)
        => Fill(MakeStoneButton(parent, label, size, onClick, bright: light));

    private static void SetSelected(Button b, bool selected, Color idle) => SetStoneSelected(b, selected);

    // as colunas e as janelas ganham a moldura de pedra com tijolos; linhas e listas continuam simples
    private static Image MakePanel(Transform parent, string name, Color color)
        => name == "Left" || name == "Box" ? MakeStonePanel(parent, name) : PortUi.MakePanel(parent, name, color);

    // ------------------------------------------------------------------ utilidades

    private static void Label(RectTransform parent, string text, ref float y, float height = 46f)
    {
        var t = MakeText(parent, text, 28, Muted);
        Row(t.rectTransform, ref y, height);
    }

    // empilha um elemento em largura total na coluna, de cima para baixo
    private static void Row(RectTransform rt, ref float y, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(44f, y - height);
        rt.offsetMax = new Vector2(-44f, y);
        y -= height + 12f;
    }

    private static void ClearChildren(Transform t)
    {
        for (int i = t.childCount - 1; i >= 0; i--)
        {
            Destroy(t.GetChild(i).gameObject);
        }
    }
}
