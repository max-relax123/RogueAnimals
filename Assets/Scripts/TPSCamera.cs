using UnityEngine;
using UnityEngine.InputSystem;

public class TPSCamera : MonoBehaviour
{
    public Transform target;
    public Vector3 normalOffset = new Vector3(0.6f, 1.6f, 0f);
    public Vector3 aimOffset = new Vector3(0.75f, 1.55f, 0f);
    public float normalDistance = 3.5f;
    public float aimDistance = 1.6f;
    public float zoomSpeed = 10f;
    public float mouseSensitivity = 0.15f;
    public float aimSensitivityMultiplier = 0.6f;
    public float minPitch = -35f;
    public float maxPitch = 65f;
    public Color crosshairColor = Color.white;
    public float normalGap = 10f;
    public float aimGap = 4f;
    public float lineLength = 8f;
    public float lineThickness = 2f;
    public float hitFeedbackDuration = 0.22f;

    public bool IsAiming { get; private set; }
    public float Yaw => yaw;

    private float yaw;
    private float pitch = 15f;
    private Vector3 currentOffset;
    private float currentDistance;
    private float currentGap;
    private Texture2D pixelTex;
    private Color activeHitColor;
    private float hitFeedbackTimer;

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        currentOffset = normalOffset;
        currentDistance = normalDistance;
        currentGap = normalGap;

        pixelTex = new Texture2D(1, 1);
        pixelTex.SetPixel(0, 0, Color.white);
        pixelTex.Apply();

        if (target != null)
        {
            yaw = target.eulerAngles.y;
        }
    }

    public void TriggerHitMarker(Color color)
    {
        activeHitColor = color;
        hitFeedbackTimer = hitFeedbackDuration;
    }

    void LateUpdate()
    {
        if (target == null || Mouse.current == null) return;

        if (hitFeedbackTimer > 0f)
        {
            hitFeedbackTimer -= Time.deltaTime;
        }

        IsAiming = Mouse.current.rightButton.isPressed;

        float activeSensitivity = IsAiming ? mouseSensitivity * aimSensitivityMultiplier : mouseSensitivity;
        Vector2 mouseDelta = Mouse.current.delta.ReadValue();
        yaw += mouseDelta.x * activeSensitivity;
        pitch -= mouseDelta.y * activeSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        Vector3 targetOffset = IsAiming ? aimOffset : normalOffset;
        float targetDistance = IsAiming ? aimDistance : normalDistance;
        float targetGap = IsAiming ? aimGap : normalGap;

        currentOffset = Vector3.Lerp(currentOffset, targetOffset, zoomSpeed * Time.deltaTime);
        currentDistance = Mathf.Lerp(currentDistance, targetDistance, zoomSpeed * Time.deltaTime);
        currentGap = Mathf.Lerp(currentGap, targetGap, zoomSpeed * Time.deltaTime);

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Quaternion horizontalRotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 focusPoint = target.position + (horizontalRotation * currentOffset);
        Vector3 desiredPosition = focusPoint - (rotation * Vector3.forward * currentDistance);

        transform.position = desiredPosition;
        transform.LookAt(focusPoint);
    }

    void OnGUI()
    {
        if (pixelTex == null) return;

        float cx = Screen.width * 0.5f;
        float cy = Screen.height * 0.5f;
        float halfThick = lineThickness * 0.5f;

        bool showingHit = hitFeedbackTimer > 0f;
        float t = showingHit ? Mathf.Clamp01(hitFeedbackTimer / hitFeedbackDuration) : 0f;
        GUI.color = showingHit ? Color.Lerp(crosshairColor, activeHitColor, t) : crosshairColor;

        GUI.DrawTexture(new Rect(cx - currentGap - lineLength, cy - halfThick, lineLength, lineThickness), pixelTex);
        GUI.DrawTexture(new Rect(cx + currentGap, cy - halfThick, lineLength, lineThickness), pixelTex);
        GUI.DrawTexture(new Rect(cx - halfThick, cy - currentGap - lineLength, lineThickness, lineLength), pixelTex);
        GUI.DrawTexture(new Rect(cx - halfThick, cy + currentGap, lineThickness, lineLength), pixelTex);
        GUI.DrawTexture(new Rect(cx - halfThick, cy - halfThick, lineThickness, lineThickness), pixelTex);

        if (showingHit)
        {
            Color tickColor = activeHitColor;
            tickColor.a = t;
            GUI.color = tickColor;

            float tickOffset = 6f + (1f - t) * 4f;
            float tickLength = 7f;
            float[] angles = { 45f, 135f, 225f, 315f };

            foreach (float angle in angles)
            {
                Matrix4x4 prevMatrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(angle, new Vector2(cx, cy));
                GUI.DrawTexture(new Rect(cx + tickOffset, cy - halfThick, tickLength, lineThickness), pixelTex);
                GUI.matrix = prevMatrix;
            }
        }
    }
}
