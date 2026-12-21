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
    private GUIStyle titleStyle, bigNumStyle, smallStyle, badgeStyle, centerStyle;
    private bool hubMenuOpen;

    void Start()
    {
        currentDistance = distance;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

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
            GUI.color = new Color(0.85f, 0.05f, 0.05f, hitFlashAlpha * 0.65f);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), vignetteTex);
            GUI.color = Color.white;
        }

        if (!hubMenuOpen) DrawCrosshair(w * 0.5f, h * 0.5f);
        if (playerHealth) DrawHealthAndStance(h);
        if (playerController) DrawAmmoPanel(w, h);
        DrawRogueliteHUD(w);

        var rm = RogueliteManager.Instance;
        if (rm && rm.isHubScene && hubMenuOpen)
        {
            DrawHubUpgradeShop(w, h, rm);
        }
        else if (rm && !rm.isHubScene && (!playerHealth || !playerHealth.isDead))
        {
            CheckStageClear(w, h, rm);
        }

        if (playerHealth && playerHealth.isDead) DrawDeathOverlay(w, h, rm);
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
        GUI.Label(new Rect(x + 12f, y + 69f, panelW - 10f, 18f), "[Space] Jump  [C] Crouch  [E] Loot  [R] Reload", smallStyle);
    }

    private void DrawAmmoPanel(float screenW, float screenH)
    {
        float panelW = 240f, panelH = 88f, x = screenW - panelW - 24f, y = screenH - 112f;
        DrawBox(new Rect(x, y, panelW, panelH), new Color(0.06f, 0.08f, 0.1f, 0.72f));
        GUI.Label(new Rect(x + 14f, y + 6f, 210f, 20f), playerController.CurrentWeaponName, titleStyle);

        if (playerController.isReloading)
        {
            GUI.Label(new Rect(x + 14f, y + 28f, 180f, 28f), "RELOADING...", titleStyle);
            Rect rBg = new Rect(x + 14f, y + 54f, panelW - 28f, 12f);
            DrawBox(rBg, new Color(0.15f, 0.17f, 0.2f, 0.9f));
            DrawBox(new Rect(rBg.x, rBg.y, rBg.width * Mathf.Clamp01(playerController.reloadProgress), rBg.height), new Color(0.95f, 0.75f, 0.2f, 1f));
        }
        else
        {
            int ammo = playerController.ActiveAmmo;
            int mag = playerController.ActiveMagSize;
            GUI.Label(new Rect(x + 14f, y + 24f, 110f, 36f), ammo.ToString("00"), bigNumStyle);
            GUI.Label(new Rect(x + 62f, y + 36f, 90f, 24f), $"/ {playerController.ActiveReserve}", titleStyle);

            int pips = Mathf.Max(mag, 1);
            float pipW = ((panelW - 28f) - (pips - 1) * 2f) / pips;
            for (int i = 0; i < pips; i++)
            {
                Color pipCol = i < ammo
                    ? (ammo <= Mathf.CeilToInt(mag * 0.25f) ? new Color(0.95f, 0.25f, 0.2f, 1f) : new Color(0.95f, 0.8f, 0.25f, 1f))
                    : new Color(0.2f, 0.22f, 0.26f, 0.7f);
                DrawBox(new Rect(x + 14f + i * (pipW + 2f), y + 64f, pipW, 10f), pipCol);
            }
        }
    }

    private void DrawRogueliteHUD(float screenW)
    {
        var rm = RogueliteManager.Instance;
        if (!rm) return;

        DrawBox(new Rect(24f, 20f, 250f, 64f), new Color(0.06f, 0.08f, 0.1f, 0.75f));
        if (rm.isHubScene)
        {
            GUI.Label(new Rect(36f, 26f, 230f, 22f), $"ANIMAL HUB | BANK: {rm.totalCoins} COINS", titleStyle);
            GUI.Label(new Rect(36f, 48f, 230f, 22f), "Press [B] for Upgrades & Start Run", smallStyle);
        }
        else
        {
            GUI.Label(new Rect(36f, 26f, 230f, 22f), $"STAGE {rm.currentStage} | RUN COINS: {rm.runCoins}", titleStyle);
            string powers = rm.activePowers.Count > 0 ? string.Join(", ", rm.activePowers) : "None";
            GUI.Label(new Rect(36f, 48f, 230f, 22f), $"Powers: {powers}", smallStyle);
        }

        EnemyAI[] enemies = FindObjectsByType<EnemyAI>();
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
            GUI.Label(new Rect(x, y, panelW, 32f), $"HOSTILES: {alive} / {enemies.Length}", badgeStyle);
        }
    }

    private void DrawHubUpgradeShop(float w, float h, RogueliteManager rm)
    {
        float boxW = 420f, boxH = 310f, x = (w - boxW) * 0.5f, y = (h - boxH) * 0.5f;
        DrawBox(new Rect(x, y, boxW, boxH), new Color(0.07f, 0.09f, 0.12f, 0.94f));
        GUI.Label(new Rect(x, y + 14f, boxW, 28f), $"HUB UPGRADE STATION  |  COINS: {rm.totalCoins}", badgeStyle);

        int hpCost = rm.GetUpgradeCost(rm.hpUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 58f, boxW - 60f, 38f), $"Max Health Lv.{rm.hpUpgradeLevel} (+20% HP) — {hpCost} Coins"))
            rm.BuyUpgrade(0);

        int dmgCost = rm.GetUpgradeCost(rm.damageUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 106f, boxW - 60f, 38f), $"Weapon Damage Lv.{rm.damageUpgradeLevel} (+15% DMG) — {dmgCost} Coins"))
            rm.BuyUpgrade(1);

        int spdCost = rm.GetUpgradeCost(rm.speedUpgradeLevel);
        if (GUI.Button(new Rect(x + 30f, y + 154f, boxW - 60f, 38f), $"Move Speed Lv.{rm.speedUpgradeLevel} (+8% SPD) — {spdCost} Coins"))
            rm.BuyUpgrade(2);

        if (GUI.Button(new Rect(x + 30f, y + 215f, boxW - 60f, 44f), "ENTER RUN ARENA"))
        {
            hubMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            rm.StartNewRun();
        }

        if (GUI.Button(new Rect(x + 140f, y + 268f, 140f, 28f), "Close [B]"))
        {
            hubMenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void CheckStageClear(float w, float h, RogueliteManager rm)
    {
        EnemyAI[] enemies = FindObjectsByType<EnemyAI>();
        if (enemies.Length == 0) return;

        foreach (EnemyAI e in enemies)
        {
            var hp = e.GetComponent<Health>();
            if (!hp || !hp.isDead) return;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        float boxW = 380f, boxH = 180f, x = (w - boxW) * 0.5f, y = (h - boxH) * 0.35f;
        DrawBox(new Rect(x, y, boxW, boxH), new Color(0.06f, 0.08f, 0.1f, 0.9f));
        GUI.Label(new Rect(x, y + 16f, boxW, 30f), $"STAGE {rm.currentStage} CLEARED! (Loot Chests First!)", badgeStyle);

        if (GUI.Button(new Rect(x + 30f, y + 60f, boxW - 60f, 40f), $"NEXT STAGE (Stage {rm.currentStage + 1})"))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            rm.AdvanceStage();
        }

        if (GUI.Button(new Rect(x + 30f, y + 112f, boxW - 60f, 40f), $"EXTRACT TO HUB (+{rm.runCoins} Coins)"))
        {
            rm.ReturnToHub(true);
        }
    }

    private void DrawDeathOverlay(float screenW, float screenH, RogueliteManager rm)
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        DrawBox(new Rect(0f, 0f, screenW, screenH), new Color(0.05f, 0f, 0f, 0.68f));
        GUI.Label(new Rect(0f, screenH * 0.4f - 30f, screenW, 50f), "YOU WERE ELIMINATED", centerStyle);
        int kept = rm ? Mathf.FloorToInt(rm.runCoins * 0.5f) : 0;
        if (GUI.Button(new Rect(screenW * 0.5f - 120f, screenH * 0.4f + 35f, 240f, 42f), $"RETURN TO HUB (+{kept} Coins)"))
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
