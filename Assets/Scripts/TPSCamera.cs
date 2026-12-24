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
    private GUIStyle titleStyle, bigNumStyle, smallStyle, badgeStyle, centerStyle, goldStyle, cardDescStyle, storyStyle;
    private bool hubMenuOpen;
    private int shopTab = 0;
    private int storyPage = 0;

    public bool IsHubShopOpen => hubMenuOpen;

    public bool IsAnyMenuOpen
    {
        get
        {
            var rm = RogueliteManager.Instance;
            bool draft = rm && rm.pendingLevelUpChoices > 0;
            bool dead = playerHealth && playerHealth.isDead;
            return hubMenuOpen || draft || dead;
        }
    }

    public void ToggleHubShop()
    {
        var rm = RogueliteManager.Instance;
        if (rm) rm.isHubScene = true;

        hubMenuOpen = !hubMenuOpen;
        Cursor.lockState = hubMenuOpen ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = hubMenuOpen;
    }

    void Start()
    {
        currentDistance = distance;
        hubMenuOpen = false;
        Time.timeScale = 1f;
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
        bool levelDraftOpen = rm && rm.pendingLevelUpChoices > 0 && (!playerHealth || !playerHealth.isDead);

        if (levelDraftOpen)
        {
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (Keyboard.current != null)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame) rm.SelectLevelUpPerk(0);
                else if (Keyboard.current.digit2Key.wasPressedThisFrame) rm.SelectLevelUpPerk(1);
                else if (Keyboard.current.digit3Key.wasPressedThisFrame) rm.SelectLevelUpPerk(2);
            }
            return;
        }
        else if (Time.timeScale == 0f)
        {
            Time.timeScale = 1f;
        }

        if (hubMenuOpen && Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
            ToggleHubShop();

        if (!IsAnyMenuOpen && (!playerController || !playerController.debugPreviewMode) && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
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
        if (!target || Mouse.current == null) return;

        if (playerController && playerController.debugPreviewMode)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Mouse.current.rightButton.isPressed)
            {
                Vector2 d = Mouse.current.delta.ReadValue();
                yaw += d.x * mouseSensitivity;
                pitch = Mathf.Clamp(pitch - d.y * mouseSensitivity, -25f, 55f);
            }
            Quaternion debugRot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 debugPivot = target.position + Vector3.up * 0.95f;
            transform.position = debugPivot - (debugRot * Vector3.forward) * 2.1f;
            transform.rotation = debugRot;
            return;
        }

        if (IsAnyMenuOpen) return;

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
        cardDescStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.85f, 0.92f, 0.98f, 1f) } };
        storyStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, alignment = TextAnchor.UpperLeft, normal = { textColor = new Color(0.88f, 0.94f, 1f, 0.96f) } };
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

        var rm = RogueliteManager.Instance;
        bool levelDraftOpen = rm && rm.pendingLevelUpChoices > 0 && (!playerHealth || !playerHealth.isDead);

        if (!IsAnyMenuOpen) DrawCrosshair(w * 0.5f, h * 0.5f);
        if (playerHealth) DrawHealthAndStance(h);
        if (playerController) DrawAmmoPanel(w, h);
        DrawRogueliteHUD(w);

        if (levelDraftOpen)
            DrawLevelUpCards(w, h, rm);
        else if (rm && rm.isHubScene && hubMenuOpen)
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

        string swordHint = playerController && playerController.hasSnowSword ? " | [V] Sword" : "";
        GUI.Label(new Rect(x + 12f, y + 69f, panelW - 10f, 18f), $"[C] Cover/Crouch | [R] Snow{swordHint}", smallStyle);
    }

    private void DrawAmmoPanel(float screenW, float screenH)
    {
        float panelW = 240f, panelH = 88f, x = screenW - panelW - 24f, y = screenH - 112f;
        DrawBox(new Rect(x, y, panelW, panelH), new Color(0.06f, 0.08f, 0.1f, 0.72f));
        GUI.Label(new Rect(x + 14f, y + 6f, 210f, 20f), playerController.hasSnowSword ? "SNOW SWORD & SNOWBALLS" : "PACKED SNOWBALLS", titleStyle);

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
            for (int i = 0; i != pips; i++)
            {
                Color pipCol = i < ammo ? new Color(0.65f, 0.94f, 1f, 1f) : new Color(0.2f, 0.22f, 0.26f, 0.7f);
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
        GUI.Label(new Rect(58f, 26f, 250f, 24f), isHub ? $"COINS: {totalCoins}" : $"COINS: {runCoins}  (BANK: {totalCoins})", goldStyle);

        GUIStyle expStyle = new GUIStyle(titleStyle) { fontSize = 12, normal = { textColor = new Color(0.25f, 0.96f, 0.8f, 1f) } };
        GUI.Label(new Rect(36f, 52f, 110f, 20f), $"LEVEL {lvl}", expStyle);
        GUI.Label(new Rect(150f, 52f, 155f, 20f), $"EXP: {curExp} / {nextExp}", expStyle);

        Rect xpBg = new Rect(36f, 74f, 270f, 12f);
        DrawBox(xpBg, new Color(0.14f, 0.18f, 0.22f, 0.95f));
        DrawBox(new Rect(xpBg.x, xpBg.y, xpBg.width * Mathf.Clamp01((float)curExp / nextExp), xpBg.height), new Color(0.18f, 0.92f, 0.72f, 1f));
        GUI.Label(new Rect(36f, 91f, 270f, 20f), isHub ? "HUB: Walk to Shop Stand & Press [E]" : $"ROOM {(rm ? rm.currentStage : 1)} — Clear All Hostiles", smallStyle);

        EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        if (enemies.Length > 0)
        {
            int alive = 0;
            foreach (EnemyAI e in enemies) { var hp = e.GetComponent<Health>(); if (!hp || !hp.isDead) alive++; }
            float panelW = 175f, x = screenW - panelW - 24f, y = 20f;
            DrawBox(new Rect(x, y, panelW, 32f), new Color(0.06f, 0.08f, 0.1f, 0.72f));
            GUI.Label(new Rect(x, y, panelW, 32f), $"HOSTILES: {alive}", badgeStyle);
        }
    }

    private void DrawLevelUpCards(float w, float h, RogueliteManager rm)
    {
        DrawBox(new Rect(0f, 0f, w, h), new Color(0.03f, 0.05f, 0.08f, 0.78f));
        GUIStyle header = new GUIStyle(badgeStyle) { fontSize = 26, normal = { textColor = new Color(0.25f, 0.98f, 0.8f, 1f) } };
        GUI.Label(new Rect(0f, h * 0.22f, w, 40f), $"LEVEL {rm.playerLevel}! CHOOSE AN UPGRADE ({rm.pendingLevelUpChoices} LEFT)", header);

        float cardW = 220f, cardH = 240f, gap = 24f;
        float startX = (w - (cardW * 3 + gap * 2)) * 0.5f, startY = h * 0.34f;

        for (int i = 0; i != 3; i++)
        {
            GetPerkInfo(rm.currentPerkChoices[i], out string perkName, out string perkDesc, out Color accent);
            float cx = startX + i * (cardW + gap);
            DrawBox(new Rect(cx, startY, cardW, cardH), new Color(0.08f, 0.11f, 0.15f, 0.96f));
            DrawBox(new Rect(cx, startY, cardW, 8f), accent);
            GUIStyle cardTitle = new GUIStyle(badgeStyle) { fontSize = 15, normal = { textColor = accent } };
            GUI.Label(new Rect(cx + 10f, startY + 24f, cardW - 20f, 32f), perkName, cardTitle);
            GUI.Label(new Rect(cx + 14f, startY + 68f, cardW - 28f, 95f), perkDesc, cardDescStyle);
            if (GUI.Button(new Rect(cx + 25f, startY + cardH - 52f, cardW - 50f, 38f), $"SELECT [{i + 1}]")) rm.SelectLevelUpPerk(i);
        }
    }

    private void GetPerkInfo(LevelPerkType perk, out string title, out string desc, out Color col)
    {
        switch (perk)
        {
            case LevelPerkType.MaxHealth: title = "TITAN VITALITY"; desc = "+25% Max Health and immediately restore full HP."; col = new Color(0.25f, 0.9f, 0.45f, 1f); break;
            case LevelPerkType.MaxSnowballs: title = "PACKED QUIVER"; desc = "+2 Max Snowball capacity and refill your snowballs."; col = new Color(0.45f, 0.92f, 1f, 1f); break;
            case LevelPerkType.AllDamage: title = "FROSTBITE CORE"; desc = "+20% Damage with both Snowballs and Snow Sword."; col = new Color(1f, 0.45f, 0.25f, 1f); break;
            case LevelPerkType.ReloadSpeed: title = "RAPID SCOOPER"; desc = "+25% faster ground snow-scooping reload speed."; col = new Color(0.35f, 0.8f, 1f, 1f); break;
            case LevelPerkType.MoveSpeed: title = "GLACIER STRIDE"; desc = "+15% movement and sprint speed across the ice."; col = new Color(0.95f, 0.85f, 0.25f, 1f); break;
            case LevelPerkType.CritChance: title = "SHATTER CRIT"; desc = "+15% Critical Hit Chance on all snowball throws."; col = new Color(0.95f, 0.35f, 0.85f, 1f); break;
            case LevelPerkType.Vampirism: title = "VAMPIRIC FROST"; desc = "Heal 12% of all snowball damage dealt to enemies."; col = new Color(0.95f, 0.22f, 0.32f, 1f); break;
            case LevelPerkType.CoinMagnetGreed: title = "BLIZZARD GREED"; desc = "+50% bonus Gold Coins earned from enemies and chests."; col = new Color(1f, 0.82f, 0.15f, 1f); break;
            case LevelPerkType.AbilityCooldown: title = "QUICK REFLEXES"; desc = "-25% cooldown on your [Q] Active Ability."; col = new Color(0.4f, 0.65f, 1f, 1f); break;
            default: title = "GLACIAL EDGE"; desc = "+35% Snow Sword slash damage."; col = new Color(0.25f, 0.98f, 0.95f, 1f); break;
        }
    }

    private void DrawHubUpgradeShop(float w, float h, RogueliteManager rm)
    {
        float boxW = 840f, boxH = 420f, x = (w - boxW) * 0.5f, y = (h - boxH) * 0.5f;
        DrawBox(new Rect(x, y, boxW, boxH), new Color(0.06f, 0.08f, 0.11f, 0.96f));
        GUI.Label(new Rect(x, y + 10f, boxW, 26f), $"FROSTED OUTPOST — SHOP & COMMAND  |  COINS: {rm.totalCoins}", badgeStyle);

        float leftX = x + 22f, leftW = 430f, topY = y + 44f, colH = 315f;
        DrawBox(new Rect(leftX, topY, leftW, colH), new Color(0.09f, 0.12f, 0.16f, 0.95f));
        DrawBox(new Rect(leftX, topY, leftW, 5f), new Color(1f, 0.82f, 0.2f, 1f));
        GUIStyle leftHeader = new GUIStyle(badgeStyle) { fontSize = 13, normal = { textColor = new Color(1f, 0.86f, 0.25f, 1f) } };
        GUI.Label(new Rect(leftX, topY + 10f, leftW, 22f), "FLIPPER FINN (LEFT PENGUIN) — GEAR & OUTFITS", leftHeader);
        GUI.Label(new Rect(leftX + 14f, topY + 32f, leftW - 28f, 20f), "Got shiny coins? Stock up on gear before heading into battle!", smallStyle);

        if ((shopTab == 1 && HubShopStation.PowersBlocked) || (shopTab == 2 && HubShopStation.CosmeticsBlocked))
            shopTab = 0;

        float tabW = (leftW - 38f) / 3f;
        if (GUI.Button(new Rect(leftX + 14f, topY + 56f, tabW, 28f), shopTab == 0 ? "[ ARMORY ]" : "Armory")) shopTab = 0;

        GUI.enabled = !HubShopStation.PowersBlocked;
        string abilitiesTabTxt = HubShopStation.PowersBlocked ? "Available later" : (shopTab == 1 ? "[ ABILITIES ]" : "Abilities");
        if (GUI.Button(new Rect(leftX + 19f + tabW, topY + 56f, tabW, 28f), abilitiesTabTxt)) shopTab = 1;

        GUI.enabled = !HubShopStation.CosmeticsBlocked;
        string cosmeticsTabTxt = HubShopStation.CosmeticsBlocked ? "Available later" : (shopTab == 2 ? "[ COSMETICS ]" : "Cosmetics");
        if (GUI.Button(new Rect(leftX + 24f + tabW * 2f, topY + 56f, tabW, 28f), cosmeticsTabTxt)) shopTab = 2;
        GUI.enabled = true;

        if (shopTab == 0)
        {
            if (GUI.Button(new Rect(leftX + 14f, topY + 94f, leftW - 28f, 36f), rm.snowSwordPurchased ? "CRYSTAL SNOW SWORD — OWNED ([V] / [2])" : "BUY CRYSTAL SNOW SWORD — 200 Coins")) rm.BuySnowSword(200);
            if (GUI.Button(new Rect(leftX + 14f, topY + 136f, leftW - 28f, 32f), $"Base Health Lv.{rm.hpUpgradeLevel} (+20% HP) — {rm.GetUpgradeCost(rm.hpUpgradeLevel)} Coins")) rm.BuyUpgrade(0);
            if (GUI.Button(new Rect(leftX + 14f, topY + 174f, leftW - 28f, 32f), $"Base Damage Lv.{rm.damageUpgradeLevel} (+15% DMG) — {rm.GetUpgradeCost(rm.damageUpgradeLevel)} Coins")) rm.BuyUpgrade(1);
            if (GUI.Button(new Rect(leftX + 14f, topY + 212f, leftW - 28f, 32f), $"Move Speed Lv.{rm.speedUpgradeLevel} (+8% SPD) — {rm.GetUpgradeCost(rm.speedUpgradeLevel)} Coins")) rm.BuyUpgrade(2);
            if (GUI.Button(new Rect(leftX + 14f, topY + 250f, leftW - 28f, 32f), $"Snow Scoop Speed Lv.{rm.reloadUpgradeLevel} (+16%) — {rm.GetUpgradeCost(rm.reloadUpgradeLevel)} Coins")) rm.BuyUpgrade(3);
        }
        else if (shopTab == 1)
        {
            GUI.Label(new Rect(leftX + 14f, topY + 92f, leftW - 28f, 20f), "Discover abilities inside battle rooms, then unlock permanently:", smallStyle);
            string dashTxt = !rm.dashDiscovered ? "DASH — ??? (Discover in a Battle first)" : (rm.dashUnlocked ? (rm.equippedAbility == ActiveAbilityType.Dash ? "DASH — EQUIPPED [Q]" : "DASH — UNLOCKED (Equip)") : "UNLOCK DASH — 150 Coins");
            if (GUI.Button(new Rect(leftX + 14f, topY + 118f, leftW - 28f, 40f), dashTxt)) rm.BuyOrEquipAbility(ActiveAbilityType.Dash, 150);
            string shockTxt = !rm.shockwaveDiscovered ? "FROST SHOCKWAVE — ??? (Discover in a Battle first)" : (rm.shockwaveUnlocked ? (rm.equippedAbility == ActiveAbilityType.Shockwave ? "FROST SHOCKWAVE — EQUIPPED [Q]" : "FROST SHOCKWAVE — UNLOCKED (Equip)") : "UNLOCK FROST SHOCKWAVE — 150 Coins");
            if (GUI.Button(new Rect(leftX + 14f, topY + 166f, leftW - 28f, 40f), shockTxt)) rm.BuyOrEquipAbility(ActiveAbilityType.Shockwave, 150);
            string overTxt = !rm.overdriveDiscovered ? "BLIZZARD OVERDRIVE — ??? (Discover in a Battle first)" : (rm.overdriveUnlocked ? (rm.equippedAbility == ActiveAbilityType.Overdrive ? "BLIZZARD OVERDRIVE — EQUIPPED [Q]" : "BLIZZARD OVERDRIVE — UNLOCKED (Equip)") : "UNLOCK BLIZZARD OVERDRIVE — 150 Coins");
            if (GUI.Button(new Rect(leftX + 14f, topY + 214f, leftW - 28f, 40f), overTxt)) rm.BuyOrEquipAbility(ActiveAbilityType.Overdrive, 150);
        }
        else
        {
            if (GUI.Button(new Rect(leftX + 14f, topY + 96f, leftW - 28f, 38f), rm.santaHatOwned ? (rm.equippedCosmetic == CosmeticType.SantaHat ? "SANTA HAT — WEARING (Remove)" : "SANTA HAT — OWNED (Wear)") : "BUY SANTA HAT — 120 Coins")) rm.BuyOrEquipCosmetic(CosmeticType.SantaHat, 120);
            if (GUI.Button(new Rect(leftX + 14f, topY + 142f, leftW - 28f, 38f), rm.iceCrownOwned ? (rm.equippedCosmetic == CosmeticType.IceCrown ? "CRYSTAL ICE CROWN — WEARING (Remove)" : "CRYSTAL ICE CROWN — OWNED (Wear)") : "BUY CRYSTAL ICE CROWN — 180 Coins")) rm.BuyOrEquipCosmetic(CosmeticType.IceCrown, 180);
            if (GUI.Button(new Rect(leftX + 14f, topY + 188f, leftW - 28f, 38f), rm.redScarfOwned ? (rm.equippedCosmetic == CosmeticType.RedScarf ? "COZY RED SCARF — WEARING (Remove)" : "COZY RED SCARF — OWNED (Wear)") : "BUY COZY RED SCARF — 90 Coins")) rm.BuyOrEquipCosmetic(CosmeticType.RedScarf, 90);
            if (GUI.Button(new Rect(leftX + 14f, topY + 234f, leftW - 28f, 38f), rm.coolShadesOwned ? (rm.equippedCosmetic == CosmeticType.CoolShades ? "COOL PENGUIN SHADES — WEARING (Remove)" : "COOL PENGUIN SHADES — OWNED (Wear)") : "BUY COOL PENGUIN SHADES — 150 Coins")) rm.BuyOrEquipCosmetic(CosmeticType.CoolShades, 150);
        }
        float rightX = leftX + leftW + 16f, rightW = boxW - leftW - 60f;
        DrawBox(new Rect(rightX, topY, rightW, colH), new Color(0.08f, 0.13f, 0.18f, 0.95f));
        DrawBox(new Rect(rightX, topY, rightW, 5f), new Color(0.28f, 0.88f, 1f, 1f));
        GUIStyle rightHeader = new GUIStyle(badgeStyle) { fontSize = 13, normal = { textColor = new Color(0.35f, 0.92f, 1f, 1f) } };
        GUI.Label(new Rect(rightX, topY + 10f, rightW, 22f), "COMMANDER PIP (RIGHT PENGUIN)", rightHeader);
        string[] storyChapters = new string[]
        {
"Thank goodness you're here, recruit! Warlord King Blubber and his rogue Frost-Beak Raiders ambushed our Southern Rookeries at dawn.\n\nThey seized the Great Sardine Vaults and drove our peaceful colony out into the blizzard. My scouts are pinned down—we need a fearless warrior to fight back!",
"Those rogue penguins have fortified the frozen arenas with ice barricades and heavy snow-launchers.\n\nEvery enemy you defeat drops Golden Coins and Battle EXP. Spend your coins with Finn on the left to sharpen your gear, and choose new perks as you level up!",
"Clear every hostile in a room to unlock the exit portal and push deeper into Blubber's stronghold.\n\nEven if you fall in battle, bring back half your coins and any new abilities you discovered so Finn can unlock them permanently. Are you ready to march?"
        };
        DrawBox(new Rect(rightX + 14f, topY + 38f, rightW - 28f, 175f), new Color(0.05f, 0.08f, 0.12f, 0.85f));
        GUI.Label(new Rect(rightX + 22f, topY + 46f, rightW - 44f, 160f), storyChapters[storyPage], storyStyle);
        if (GUI.Button(new Rect(rightX + 14f, topY + 219f, rightW - 28f, 26f), $"Read Next Part ({storyPage + 1} / 3)")) storyPage = (storyPage + 1) % 3;
        if (GUI.Button(new Rect(rightX + 14f, topY + 253f, rightW - 28f, 46f), "HELP PIP — START BATTLE!"))
        {
            hubMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            rm.StartNewRun();
        }
        if (GUI.Button(new Rect(x + (boxW - 160f) * 0.5f, y + boxH - 44f, 160f, 32f), "Close [E / B]")) ToggleHubShop();
    }
    private void DrawDeathOverlay(float screenW, float screenH, RogueliteManager rm)
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        DrawBox(new Rect(0f, 0f, screenW, screenH), new Color(0.05f, 0f, 0f, 0.68f));
        GUI.Label(new Rect(0f, screenH * 0.4f - 30f, screenW, 50f), "YOU WERE ELIMINATED", centerStyle);
        if (GUI.Button(new Rect(screenW * 0.5f - 120f, screenH * 0.4f + 35f, 240f, 42f), "RETURN TO HUB")) { if (rm) rm.ReturnToHub(false); }
    }
    private void DrawBox(Rect rect, Color col) { GUI.color = col; GUI.DrawTexture(rect, dotTex); GUI.color = Color.white; }
    private Texture2D CreateVignetteTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float maxDist = size * 0.7f;
        for (int y = 0; y != size; y++)
            for (int x = 0; x != size; x++)
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Pow(Vector2.Distance(new Vector2(x, y), center) / maxDist, 2.4f))));
        tex.Apply();
        return tex;
    }
}