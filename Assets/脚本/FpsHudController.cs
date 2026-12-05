using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 第一人称 FPS 动态准星与弹药/换弹 HUD 控制器
/// 既可通过编辑器菜单永久生成到场景中，也支持运行时自动创建
/// </summary>
public class FpsHudController : MonoBehaviour
{
    [Header("目标绑定（留空自动查找场景中的玩家与武器）")]
    public PlayerControl player;
    public Weapon weapon;

    [Header("准星动态参数")]
    [Tooltip("静止腰射时的基础准星间距（像素）")]
    public float baseGap = 10f;
    [Tooltip("移动时的额外扩散")]
    public float moveExpand = 12f;
    [Tooltip("奔跑时的额外扩散")]
    public float runExpand = 22f;
    [Tooltip("空中时的额外扩散")]
    public float airExpand = 18f;
    [Tooltip("单发开火瞬间的准星扩散增量")]
    public float fireBloomKick = 12f;
    [Tooltip("准星扩散上限")]
    public float maxFireBloom = 36f;
    [Tooltip("准星回缩平滑速度")]
    public float smoothSpeed = 14f;

    [Header("UI 节点引用（自动生成并绑定）")]
    public CanvasGroup crosshairGroup;
    public RectTransform topBar;
    public RectTransform bottomBar;
    public RectTransform leftBar;
    public RectTransform rightBar;
    public Text ammoText;
    public Text reloadStatusText;
    public RectTransform reloadFillBar;
    public GameObject reloadBarRoot;

    private float currentGap;
    private float fireBloom;
    private bool isSubscribed;

    /// <summary>
    /// 运行时一键创建完整的 Canvas + 动态准星 + 弹药 HUD
    /// </summary>
    public static FpsHudController CreateRuntimeHud(PlayerControl targetPlayer, Weapon targetWeapon)
    {
        GameObject canvasObj = new GameObject("FPS_HUD_Canvas");
        FpsHudController hud = BuildHudHierarchy(canvasObj, targetPlayer, targetWeapon);
        return hud;
    }

    /// <summary>
    /// 供运行时和 Unity Editor 工具共用的 UI 层级构建方法
    /// </summary>
    public static FpsHudController BuildHudHierarchy(GameObject canvasObj, PlayerControl targetPlayer, Weapon targetWeapon)
    {
        Canvas canvas = canvasObj.GetComponent<Canvas>();
        if (canvas == null) canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (canvasObj.GetComponent<GraphicRaycaster>() == null)
        {
            canvasObj.AddComponent<GraphicRaycaster>();
        }

        FpsHudController hud = canvasObj.GetComponent<FpsHudController>();
        if (hud == null) hud = canvasObj.AddComponent<FpsHudController>();

        hud.player = targetPlayer;
        hud.weapon = targetWeapon;

        Font uiFont = LoadBuiltinFont();

        // 1. 动态十字准星容器
        GameObject crosshairObj = CreateUiObject("Crosshair", canvasObj.transform);
        RectTransform crosshairRt = crosshairObj.GetComponent<RectTransform>();
        crosshairRt.anchorMin = new Vector2(0.5f, 0.5f);
        crosshairRt.anchorMax = new Vector2(0.5f, 0.5f);
        crosshairRt.anchoredPosition = Vector2.zero;
        crosshairRt.sizeDelta = Vector2.zero;

        hud.crosshairGroup = crosshairObj.AddComponent<CanvasGroup>();
        hud.crosshairGroup.blocksRaycasts = false;
        hud.crosshairGroup.interactable = false;

        // 中心细微圆点
        CreateCrosshairPiece("CenterDot", crosshairRt, new Vector2(3f, 3f), Vector2.zero, new Color(1f, 1f, 1f, 0.9f));
        // 上下左右 4 条准星刻度
        hud.topBar = CreateCrosshairPiece("TopBar", crosshairRt, new Vector2(2.5f, 12f), new Vector2(0f, 16f), Color.white);
        hud.bottomBar = CreateCrosshairPiece("BottomBar", crosshairRt, new Vector2(2.5f, 12f), new Vector2(0f, -16f), Color.white);
        hud.leftBar = CreateCrosshairPiece("LeftBar", crosshairRt, new Vector2(12f, 2.5f), new Vector2(-16f, 0f), Color.white);
        hud.rightBar = CreateCrosshairPiece("RightBar", crosshairRt, new Vector2(12f, 2.5f), new Vector2(16f, 0f), Color.white);

        // 2. 右下角弹药与换弹面板
        GameObject ammoPanel = CreateUiObject("AmmoPanel", canvasObj.transform);
        RectTransform ammoPanelRt = ammoPanel.GetComponent<RectTransform>();
        ammoPanelRt.anchorMin = new Vector2(1f, 0f);
        ammoPanelRt.anchorMax = new Vector2(1f, 0f);
        ammoPanelRt.pivot = new Vector2(1f, 0f);
        ammoPanelRt.anchoredPosition = new Vector2(-36f, 32f);
        ammoPanelRt.sizeDelta = new Vector2(240f, 88f);

        Image panelBg = ammoPanel.AddComponent<Image>();
        panelBg.color = new Color(0.06f, 0.08f, 0.11f, 0.72f);
        panelBg.raycastTarget = false;

        // 弹药数字
        GameObject ammoTextObj = CreateUiObject("AmmoText", ammoPanelRt);
        RectTransform ammoTextRt = ammoTextObj.GetComponent<RectTransform>();
        ammoTextRt.anchorMin = new Vector2(0f, 0.35f);
        ammoTextRt.anchorMax = new Vector2(1f, 1f);
        ammoTextRt.offsetMin = new Vector2(16f, 0f);
        ammoTextRt.offsetMax = new Vector2(-16f, -6f);

        hud.ammoText = ammoTextObj.AddComponent<Text>();
        hud.ammoText.font = uiFont;
        hud.ammoText.fontSize = 34;
        hud.ammoText.fontStyle = FontStyle.Bold;
        hud.ammoText.alignment = TextAnchor.MiddleRight;
        hud.ammoText.color = Color.white;
        hud.ammoText.raycastTarget = false;
        hud.ammoText.text = "30 / 120";

        // 换弹状态文字
        GameObject reloadTextObj = CreateUiObject("ReloadStatusText", ammoPanelRt);
        RectTransform reloadTextRt = reloadTextObj.GetComponent<RectTransform>();
        reloadTextRt.anchorMin = new Vector2(0f, 0.08f);
        reloadTextRt.anchorMax = new Vector2(1f, 0.38f);
        reloadTextRt.offsetMin = new Vector2(16f, 0f);
        reloadTextRt.offsetMax = new Vector2(-16f, 0f);

        hud.reloadStatusText = reloadTextObj.AddComponent<Text>();
        hud.reloadStatusText.font = uiFont;
        hud.reloadStatusText.fontSize = 16;
        hud.reloadStatusText.alignment = TextAnchor.MiddleRight;
        hud.reloadStatusText.color = new Color(0.75f, 0.85f, 0.95f, 0.9f);
        hud.reloadStatusText.raycastTarget = false;
        hud.reloadStatusText.text = "R 换弹";

        // 换弹进度条（位于面板底部）
        GameObject reloadBgObj = CreateUiObject("ReloadProgressBar", ammoPanelRt);
        RectTransform reloadBgRt = reloadBgObj.GetComponent<RectTransform>();
        reloadBgRt.anchorMin = new Vector2(0f, 0f);
        reloadBgRt.anchorMax = new Vector2(1f, 0f);
        reloadBgRt.pivot = new Vector2(0.5f, 0f);
        reloadBgRt.anchoredPosition = Vector2.zero;
        reloadBgRt.sizeDelta = new Vector2(0f, 6f);

        Image reloadBgImg = reloadBgObj.AddComponent<Image>();
        reloadBgImg.color = new Color(1f, 1f, 1f, 0.16f);
        reloadBgImg.raycastTarget = false;

        GameObject reloadFillObj = CreateUiObject("Fill", reloadBgRt);
        RectTransform reloadFillRt = reloadFillObj.GetComponent<RectTransform>();
        reloadFillRt.anchorMin = new Vector2(0f, 0f);
        reloadFillRt.anchorMax = new Vector2(0f, 1f);
        reloadFillRt.offsetMin = Vector2.zero;
        reloadFillRt.offsetMax = Vector2.zero;

        Image reloadFillImg = reloadFillObj.AddComponent<Image>();
        reloadFillImg.color = new Color(0.32f, 0.82f, 1f, 0.95f);
        reloadFillImg.raycastTarget = false;

        hud.reloadBarRoot = reloadBgObj;
        hud.reloadFillBar = reloadFillRt;
        reloadBgObj.SetActive(false);

        // 3. 左下角简洁操作提示
        GameObject hintObj = CreateUiObject("ControlsHint", canvasObj.transform);
        RectTransform hintRt = hintObj.GetComponent<RectTransform>();
        hintRt.anchorMin = new Vector2(0f, 0f);
        hintRt.anchorMax = new Vector2(0f, 0f);
        hintRt.pivot = new Vector2(0f, 0f);
        hintRt.anchoredPosition = new Vector2(28f, 28f);
        hintRt.sizeDelta = new Vector2(680f, 34f);

        Text hintText = hintObj.AddComponent<Text>();
        hintText.font = uiFont;
        hintText.fontSize = 16;
        hintText.alignment = TextAnchor.MiddleLeft;
        hintText.color = new Color(1f, 1f, 1f, 0.65f);
        hintText.raycastTarget = false;
        hintText.text = "WASD 移动  |  Shift 奔跑  |  Space 跳跃  |  左键 射击  |  右键 开镜  |  R 换弹  |  Esc 释放鼠标";

        Outline hintOutline = hintObj.AddComponent<Outline>();
        hintOutline.effectColor = new Color(0f, 0f, 0f, 0.65f);
        hintOutline.effectDistance = new Vector2(1f, -1f);

        return hud;
    }

    void Start()
    {
        if (player == null) player = FindObjectOfType<PlayerControl>();
        if (weapon == null) weapon = FindObjectOfType<Weapon>();

        currentGap = baseGap;
        SubscribeWeaponEvents();
        RefreshAmmoDisplay();
    }

    void OnEnable()
    {
        SubscribeWeaponEvents();
    }

    void OnDisable()
    {
        UnsubscribeWeaponEvents();
    }

    void Update()
    {
        UpdateCrosshair();
        UpdateReloadBar();
    }

    private void SubscribeWeaponEvents()
    {
        if (weapon == null || isSubscribed) return;
        weapon.OnFired += HandleWeaponFired;
        weapon.OnAmmoChanged += RefreshAmmoDisplay;
        weapon.OnReloadStateChanged += HandleReloadStateChanged;
        isSubscribed = true;
    }

    private void UnsubscribeWeaponEvents()
    {
        if (weapon == null || !isSubscribed) return;
        weapon.OnFired -= HandleWeaponFired;
        weapon.OnAmmoChanged -= RefreshAmmoDisplay;
        weapon.OnReloadStateChanged -= HandleReloadStateChanged;
        isSubscribed = false;
    }

    private void HandleWeaponFired()
    {
        fireBloom = Mathf.Min(maxFireBloom, fireBloom + fireBloomKick);
    }

    private void HandleReloadStateChanged(bool reloading)
    {
        if (reloadBarRoot != null)
        {
            reloadBarRoot.SetActive(reloading);
        }
        RefreshAmmoDisplay();
    }

    private void UpdateCrosshair()
    {
        // 开火扩散平滑回缩
        fireBloom = Mathf.Lerp(fireBloom, 0f, smoothSpeed * Time.deltaTime);

        float targetGap = baseGap + fireBloom;
        float targetAlpha = 1f;

        if (player != null)
        {
            if (player.IsRunning)
            {
                targetGap += runExpand;
            }
            else
            {
                targetGap += player.MoveAmount * moveExpand;
            }

            if (!player.IsGrounded)
            {
                targetGap += airExpand;
            }

            // 开镜时准星平滑收拢并淡出，避免遮挡机瞄/瞄准镜
            targetGap = Mathf.Lerp(targetGap, baseGap * 0.45f, player.AimValue);
            targetAlpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(player.AimValue * 1.4f));
        }

        if (weapon != null && weapon.IsReloading)
        {
            targetAlpha *= 0.25f;
        }

        currentGap = Mathf.Lerp(currentGap, targetGap, smoothSpeed * Time.deltaTime);

        if (crosshairGroup != null)
        {
            crosshairGroup.alpha = Mathf.Lerp(crosshairGroup.alpha, targetAlpha, smoothSpeed * Time.deltaTime);
        }

        // 根据当前间距定位四条准星刻度
        if (topBar != null) topBar.anchoredPosition = new Vector2(0f, currentGap + topBar.sizeDelta.y * 0.5f);
        if (bottomBar != null) bottomBar.anchoredPosition = new Vector2(0f, -(currentGap + bottomBar.sizeDelta.y * 0.5f));
        if (leftBar != null) leftBar.anchoredPosition = new Vector2(-(currentGap + leftBar.sizeDelta.x * 0.5f), 0f);
        if (rightBar != null) rightBar.anchoredPosition = new Vector2(currentGap + rightBar.sizeDelta.x * 0.5f, 0f);
    }

    private void UpdateReloadBar()
    {
        if (weapon == null || reloadFillBar == null) return;
        if (!weapon.IsReloading) return;

        reloadFillBar.anchorMax = new Vector2(Mathf.Clamp01(weapon.ReloadProgress), 1f);
    }

    private void RefreshAmmoDisplay()
    {
        if (weapon == null || ammoText == null) return;

        ammoText.text = $"{weapon.CurrentAmmo} / {weapon.ReserveAmmo}";

        // 低弹药高亮提示
        float ammoRatio = weapon.MagazineSize > 0 ? (float)weapon.CurrentAmmo / weapon.MagazineSize : 1f;
        if (weapon.CurrentAmmo <= 0)
        {
            ammoText.color = new Color(1f, 0.35f, 0.35f, 1f);
        }
        else if (ammoRatio <= 0.25f)
        {
            ammoText.color = new Color(1f, 0.78f, 0.28f, 1f);
        }
        else
        {
            ammoText.color = Color.white;
        }

        if (reloadStatusText != null)
        {
            if (weapon.IsReloading)
            {
                reloadStatusText.text = "换弹中...";
                reloadStatusText.color = new Color(0.38f, 0.86f, 1f, 1f);
            }
            else if (weapon.CurrentAmmo <= 0 && weapon.ReserveAmmo <= 0)
            {
                reloadStatusText.text = "弹药耗尽";
                reloadStatusText.color = new Color(1f, 0.45f, 0.45f, 1f);
            }
            else if (ammoRatio <= 0.25f)
            {
                reloadStatusText.text = "弹药偏低 - 按 R 换弹";
                reloadStatusText.color = new Color(1f, 0.78f, 0.28f, 0.95f);
            }
            else
            {
                reloadStatusText.text = "R 换弹";
                reloadStatusText.color = new Color(0.75f, 0.85f, 0.95f, 0.8f);
            }
        }
    }

    private static GameObject CreateUiObject(string name, Transform parent)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private static RectTransform CreateCrosshairPiece(string name, Transform parent, Vector2 size, Vector2 pos, Color color)
    {
        GameObject obj = CreateUiObject(name, parent);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;

        Image img = obj.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;

        Outline outline = obj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.75f);
        outline.effectDistance = new Vector2(1f, -1f);

        return rt;
    }

    private static Font LoadBuiltinFont()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
        return font;
    }
}
