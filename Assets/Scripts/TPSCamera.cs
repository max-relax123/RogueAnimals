using UnityEngine;
using UnityEngine.InputSystem;

public class TPSCamera : MonoBehaviour
{
    public Transform target;
    public Vector3 shoulderOffset = new Vector3(0.45f, 1.55f, 0f);
    public float distance = 3.2f, aimDistance = 1.9f, mouseSensitivity = 0.15f, minPitch = -35f, maxPitch = 65f, zoomSpeed = 12f;

    private float yaw, pitch = 12f, currentDistance, hitMarkerTimer, delayedHealth = 100f, lastHealth = 100f, hitFlashAlpha, suppressionAlpha, nearMissFlinch;
    private Color hitMarkerColor = Color.white;
    private Texture2D dotTex, vignetteTex;
    private TPSController playerController;
    private Health playerHealth;
    private GUIStyle titleStyle, bigNumStyle, smallStyle, badgeStyle, centerStyle, goldStyle;
    private bool hubMenuOpen;

    void Start()
    {
        currentDistance = distance;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (!RogueliteManager.Instance && !FindAnyObjectByType<RogueliteManager>())
        {
            var rmObj = new GameObject("RogueliteManager");
            var rm = rmObj.AddComponent<RogueliteManager>();
            rm.isHubScene = false;
        }

        dotTex = new Texture2D(1, 1);
        dotTex.SetPixel(0, 0, Color.white);
        dotTex.Apply();

        vignetteTex = CreateVignetteTexture(128);

        if (!target)
        {
            var ctrl = FindAnyObjectByType<TPSController>();
            if (ctrl) target = ctrl.transform;
        }
        if (target)
        {
            yaw = target.eulerAngles.y;
            playerController = target.GetComponent<TPSController>();
            playerHealth = target.GetComponent<Health>();
            if (!playerHealth) playerHealth = target.gameObject.AddComponent<Health>();
            delayedHealth = lastHealth = playerHealth.maxHealth;
        }
    }

    public void TriggerHitMarker(Color color)
    {
        hitMarkerColor = color;
        hitMarkerTimer = 0.22f;
    }

    public void TriggerNearMissEffect(float closeness)
    {
        suppressionAlpha = Mathf.Clamp01(suppressionAlpha + 0.35f + closeness * 0.45f);
        nearMissFlinch = Mathf.Clamp01(nearMissFlinch + 0.4f + closeness * 0.6f);
    }

    void Update()
    {
        if (hitMarkerTimer > 0f) hitMarkerTimer -= Time.deltaTime;
        hitFlashAlpha = Mathf.MoveTowards(hitFlashAlpha, 0f, 1.8f * Time.deltaTime);
        suppressionAlpha = Mathf.MoveTowards(suppressionAlpha, 0f, 1.4f * Time.deltaTime);
        nearMissFlinch = Mathf.MoveTowards(nearMissFlinch, 0f, 6.5f * Time.deltaTime);

        var rm = RogueliteManager.Instance;
        if (rm && rm.isHubScene && Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
        {
            hubMenuOpen = !hubMenuOpen;
            Cursor.lockState = hubMenuOpen ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = hubMenuOpen;
        }

        if (playerHealth)
        {
            if (playerHealth.currentHealth < lastHealth)
                hitFlashAlpha = Mathf.Clamp01(hitFlashAlpha + (lastHealth - playerHealth.currentHealth) / 35f);
            lastHealth = playerHealth.currentHealth;
            delayedHealth = Mathf.MoveTowards(delayedHealth, playerHealth.currentHealth, 35f * Time.deltaTime);
        }
    }
    void LateUpdate()
    {
        if (!target || Mouse.current == null || hubMenuOpen) return;
        if (playerHealth && playerHealth.isDead) return;

        Vector2 delta = Mouse.current.delta.ReadValue();
        yaw += delta.x * mouseSensitivity;
        pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, minPitch, maxPitch);

        bool aiming = Mouse.current.rightButton.isPressed;
        currentDistance = Mathf.Lerp(currentDistance, aiming ? aimDistance : distance, zoomSpeed * Time.deltaTime);

        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.position + Vector3.up * shoulderOffset.y + (rot * Vector3.right) * shoulderOffset.x;
        transform.position = pivot - (rot * Vector3.forward) * currentDistance;
        transform.rotation = rot;

        if (nearMissFlinch > 0.001f)
            transform.rotation = rot * Quaternion.AngleAxis(Mathf.Sin(Time.time * 55f) * 1.6f * nearMissFlinch, Vector3.forward) * Quaternion.Euler(-1.2f * nearMissFlinch, 0f, 0f);
    }

    private void InitStyles()
    {
        if (titleStyle != null) return;
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.8f, 0.85f, 0.9f, 0.9f) } };
        bigNumStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Normal, normal = { textColor = new Color(0.75f, 0.78f, 0.82f, 0.85f) } };
        badgeStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        centerStyle = new GUIStyle(GUI.skin.label) { fontSize = 36, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.95f, 0.2f, 0.2f, 1f) } };
        goldStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.86f, 0.2f, 1f) } };
    }

    void OnGUI()
    {
        if (!dotTex) return;
        InitStyles();
        float w = Screen.width, h = Screen.height;

        if (suppressionAlpha > 0.01f)
        {
            GUI.color = new Color(0.05f, 0.06f, 0.08f, suppressionAlpha * 0.55f);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), vignetteTex);
            GUI.color = Color.white;
        }

        if (hitFlashAlpha > 0.01f)
        {
            GUI.color = new Color(0.35f, 0.82f, 1f, hitFlashAlpha * 0.55f);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), vignetteTex);
            GUI.color = Color.white;
        }

        if (!hubMenuOpen) DrawCrosshair(w * 0.5f, h * 0.5f);
        if (playerHealth) DrawHealthAndStance(h);
        if (playerController) DrawAmmoPanel(w, h);
        DrawRogueliteHUD(w);

        var rm = RogueliteManager.Instance;
        if (rm && rm.isHubScene && hubMenuOpen)
            DrawHubUpgradeShop(w, h, rm);

        if (playerHealth && playerHealth.isDead)
            DrawDeathOverlay(w, h, rm);
    }

    private void DrawCrosshair(float cx, float cy)
    {
        bool aiming = Mouse.current != null && Mouse.current.rightButton.isPressed;
        float gap = aiming ? 4f : 8f, len = aiming ? 7f : 9f;
        GUI.color = hitMarkerTimer > 0f ? hitMarkerColor : new Color(1f, 1f, 1f, 0.85f);
        GUI.DrawTexture(new Rect(cx - 1f, cy - 1f, 2f, 2f), dotTex);
        GUI.DrawTexture(new Rect(cx - gap - len, cy - 1f, len, 2f), dotTex);
        GUI.DrawTexture(new Rect(cx + gap, cy - 1f, len, 2f), dotTex);
        GUI.DrawTexture(new Rect(cx - 1f, cy - gap - len, 2f, len), dotTex);
        GUI.DrawTexture(new Rect(cx - 1f, cy + gap, 2f, len), dotTex);
        GUI.color = Color.white;
    }
    private void DrawHealthAndStance(float screenH)
    {
        float x = 24f, y = screenH - 112f, panelW = 290f, panelH = 88f;
        DrawBox(new Rect(x, y, panelW, panelH), new Color(0.06f, 0.08f, 0.1f, 0.72f));

        float hpPct = Mathf.Clamp01(playerHealth.currentHealth / Mathf.Max(playerHealth.maxHealth, 1f));
        float delayPct = Mathf.Clamp01(delayedHealth / Mathf.Max(playerHealth.maxHealth, 1f));

        GUI.Label(new Rect(x + 12f, y + 6f, 120f, 20f), "HEALTH", titleStyle);
        GUI.Label(new Rect(x + panelW - 95f, y + 6f, 85f, 20f), $"{Mathf.CeilToInt(playerHealth.currentHealth)} / {Mathf.CeilToInt(playerHealth.maxHealth)}", titleStyle);

        Rect barBg = new Rect(x + 12f, y + 28f, panelW - 24f, 14f);
        DrawBox(barBg, new Color(0.15f, 0.17f, 0.2f, 0.9f));
        DrawBox(new Rect(barBg.x, barBg.y, barBg.width * delayPct, barBg.height), new Color(0.95f, 0.95f, 0.95f, 0.75f));
        Color hpCol = hpPct > 0.5f ? new Color(0.22f, 0.82f, 0.42f, 1f) : (hpPct > 0.25f ? new Color(0.95f, 0.72f, 0.15f, 1f) : new Color(0.92f, 0.2f, 0.2f, 1f));
        DrawBox(new Rect(barBg.x, barBg.y, barBg.width * hpPct, barBg.height), hpCol);

        var rm = RogueliteManager.Instance;
        string abTxt = rm && rm.equippedAbility != ActiveAbilityType.None
            ? (rm.abilityTimer > 0f ? $"[Q] {rm.equippedAbility}: {rm.abilityTimer:0.0}s" : $"[Q] {rm.equippedAbility} READY")
            : "NO ABILITY";
        Color badgeCol = rm && rm.equippedAbility != ActiveAbilityType.None && rm.abilityTimer <= 0f
            ? new Color(0.18f, 0.68f, 0.92f, 0.9f)
            : new Color(0.25f, 0.3f, 0.36f, 0.85f);

        Rect badgeRect = new Rect(x + 12f, y + 48f, 175f, 20f);
        DrawBox(badgeRect, badgeCol);
        GUI.Label(badgeRect, abTxt, badgeStyle);

        if (playerController && playerController.isInCover)
        {
            Rect covRect = new Rect(x + 194f, y + 48f, 84f, 20f);
            DrawBox(covRect, new Color(0.15f, 0.65f, 0.35f, 0.9f));
            GUI.Label(covRect, "IN COVER", badgeStyle);
        }

        GUI.Label(new Rect(x + 12f, y + 69f, panelW - 10f, 18f), "[C] Cover/Crouch  [E] Loot  [R] Scoop Snow", smallStyle);
    }

    private void DrawAmmoPanel(float screenW, float screenH)
    {
        float panelW = 240f, panelH = 88f, x = screenW - panelW - 24f, y = screenH - 112f;
        DrawBox(new Rect(x, y, panelW, panelH), new Color(0.06f, 0.08f, 0.1f, 0.72f));
        GUI.Label(new Rect(x + 14f, y + 6f, 210f, 20f), playerController.CurrentWeaponName, titleStyle);

        if (playerController.isReloading)
        {
            GUI.Label(new Rect(x + 14f, y + 28f, 180f, 28f), "PACKING SNOW...", titleStyle);
            Rect rBg = new Rect(x + 14f, y + 54f, panelW - 28f, 12f);
            DrawBox(rBg, new Color(0.15f, 0.17f, 0.2f, 0.9f));
            DrawBox(new Rect(rBg.x, rBg.y, rBg.width * Mathf.Clamp01(playerController.reloadProgress), rBg.height), new Color(0.45f, 0.9f, 1f, 1f));
        }
        else
        {
            int ammo = playerController.ActiveAmmo;
            int mag = playerController.ActiveMagSize;
            GUI.Label(new Rect(x + 14f, y + 24f, 110f, 36f), ammo.ToString("00"), bigNumStyle);
            GUI.Label(new Rect(x + 62f, y + 36f, 90f, 24f), $"/ {mag:00}", titleStyle);

            int pips = Mathf.Max(mag, 1);
            float pipW = ((panelW - 28f) - (pips - 1) * 2f) / pips;
            for (int i = 0; i < pips; i++)
            {
                Color pipCol = i < ammo
                    ? new Color(0.65f, 0.94f, 1f, 1f)
                    : new Color(0.2f, 0.22f, 0.26f, 0.7f);
                DrawBox(new Rect(x + 14f + i * (pipW + 2f), y + 64f, pipW, 10f), pipCol);
            }
        }
    }
    private void DrawRogueliteHUD(float screenW)
    {
        var rm = RogueliteManager.Instance;
        int totalCoins = rm ? rm.totalCoins : 0;
        int runCoins = rm ? rm.runCoins : 0;
        int lvl = rm ? rm.playerLevel : 1;
        int curExp = rm ? rm.currentExp : 0;
        int nextExp = rm ? Mathf.Max(1, rm.expToNextLevel) : 100;
        bool isHub = rm && rm.isHubScene;

        DrawBox(new Rect(24f, 20f, 295f, 114f), new Color(0.06f, 0.08f, 0.1f, 0.82f));

        DrawBox(new Rect(36f, 29f, 16f, 16f), new Color(1f, 0.82f, 0.15f, 1f));
        if (isHub)
            GUI.Label(new Rect(58f, 26f, 250f, 24f), $"COINS: {totalCoins}", goldStyle);
        else
            GUI.Label(new Rect(58f, 26f, 250f, 24f), $"COINS: {runCoins}  (BANK: {totalCoins})", goldStyle);

        GUIStyle expStyle = new GUIStyle(titleStyle) { fontSize = 12, normal = { textColor = new Color(0.25f, 0.96f, 0.8f, 1f) } };
        GUI.Label(new Rect(36f, 52f, 110f, 20f), $"LEVEL {lvl}", expStyle);
        GUI.Label(new Rect(150f, 52f, 155f, 20f), $"EXP: {curExp} / {nextExp}", expStyle);

        Rect xpBg = new Rect(36f, 74f, 270f, 12f);
        DrawBox(xpBg, new Color(0.14f, 0.18f, 0.22f, 0.95f));
        float xpPct = Mathf.Clamp01((float)curExp / nextExp);
        DrawBox(new Rect(xpBg.x, xpBg.y, xpBg.width * xpPct, xpBg.height), new Color(0.18f, 0.92f, 0.72f, 1f));

        if (isHub)
        {
            GUI.Label(new Rect(36f, 91f, 270f, 20f), "HUB: [B] Upgrades | [C] Cover | [E] Loot", smallStyle);
        }
        else
        {
            int roomNum = rm ? rm.currentStage : 1;
            GUI.Label(new Rect(36f, 91f, 270f, 20f), $"ROOM {roomNum} — Clear All Hostiles", smallStyle);
        }

        if (rm && rm.levelUpBannerTimer > 0f)
        {
            GUIStyle lvlBanner = new GUIStyle(badgeStyle) { fontSize = 24, normal = { textColor = new Color(0.2f, 1f, 0.78f, Mathf.Clamp01(rm.levelUpBannerTimer)) } };
            GUI.Label(new Rect(screenW * 0.5f - 190f, 75f, 380f, 38f), $"LEVEL UP! REACHED LEVEL {lvl}", lvlBanner);
        }

        EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        if (enemies.Length > 0)
        {
            int alive = 0;
            foreach (EnemyAI e in enemies)
            {
                var hp = e.GetComponent<Health>();
                if (!hp || !hp.isDead) alive++;
            }
            float panelW = 175f, x = screenW - panelW - 24f, y = 20f;
            DrawBox(new Rect(x, y, panelW, 32f), new Color(0.06f, 0.08f, 0.1f, 0.72f));
            GUI.Label(new Rect(x, y, panelW, 32f), $"HOSTILES: {alive}", badgeStyle);
        }
    }

    private void DrawHubUpgradeShop(float w, float h, RogueliteManager rm)
    {
        float boxW = 430f, boxH = 395f, x = (w - boxW) * 0.5f, y = (h - boxH) * 0.5f;
        DrawBox(new Rect(x, y, boxW, boxH), new Color(0.07f, 0.09f, 0.12f, 0.94f));
        GUI.Label(new Rect(x, y + 14f, boxW, 28f), $"HUB UPGRADE STATION  |  COINS: {rm.totalCoins}", badgeStyle);

        int hpCost = rm.GetUpgradeCost(rm.hpUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 54f, boxW - 60f, 36f), $"Max Health Lv.{rm.hpUpgradeLevel} (+20% HP) — {hpCost} Coins"))
            rm.BuyUpgrade(0);

        int dmgCost = rm.GetUpgradeCost(rm.damageUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 96f, boxW - 60f, 36f), $"Snowball Damage Lv.{rm.damageUpgradeLevel} (+15% DMG) — {dmgCost} Coins"))
            rm.BuyUpgrade(1);

        int spdCost = rm.GetUpgradeCost(rm.speedUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 138f, boxW - 60f, 36f), $"Move Speed Lv.{rm.speedUpgradeLevel} (+8% SPD) — {spdCost} Coins"))
            rm.BuyUpgrade(2);

        int rldCost = rm.GetUpgradeCost(rm.reloadUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 180f, boxW - 60f, 36f), $"Snow Scoop Speed Lv.{rm.reloadUpgradeLevel} (+16% Faster) — {rldCost} Coins"))
            rm.BuyUpgrade(3);

        int capCost = rm.GetUpgradeCost(rm.capacityUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 222f, boxW - 60f, 36f), $"Snowball Capacity Lv.{rm.capacityUpgradeLevel} (+1 Max Snowball) — {capCost} Coins"))
            rm.BuyUpgrade(4);

        if (GUI.Button(new Rect(x + 30f, y + 280f, boxW - 60f, 44f), "ENTER RUN ARENA"))
        {
            hubMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            rm.StartNewRun();
        }

        if (GUI.Button(new Rect(x + 145f, y + 336f, 140f, 28f), "Close [B]"))
        {
            hubMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void DrawDeathOverlay(float screenW, float screenH, RogueliteManager rm)
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        DrawBox(new Rect(0f, 0f, screenW, screenH), new Color(0.05f, 0f, 0f, 0.68f));
        GUI.Label(new Rect(0f, screenH * 0.4f - 30f, screenW, 50f), "YOU WERE ELIMINATED", centerStyle);
        if (GUI.Button(new Rect(screenW * 0.5f - 120f, screenH * 0.4f + 35f, 240f, 42f), "RETURN TO HUB"))
        {
            if (rm) rm.ReturnToHub(false);
        }
    }

    private void DrawBox(Rect rect, Color col)
    {
        GUI.color = col;
        GUI.DrawTexture(rect, dotTex);
        GUI.color = Color.white;
    }

    private Texture2D CreateVignetteTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float maxDist = size * 0.7f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center) / maxDist;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Pow(d, 2.4f))));
            }
        tex.Apply();
        return tex;
    }
}
