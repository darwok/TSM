using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Controlador principal del jugador en primera persona para la Entrega 4 (Beta).
/// Administra movimiento, cámara, flash, disparo, inventario de piezas de llave por cada puerta del nivel
/// e interacción con puertas intermedias y de salida mediante tecla configurable en el Inspector (E).
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerPrototypeController : MonoBehaviour
{
    private const float MIN_VERTICAL_LOOK_ANGLE = -85f;
    private const float MAX_VERTICAL_LOOK_ANGLE = 85f;
    private const float MOVEMENT_NOISE_THRESHOLD_SQR = 0.1f;
    private const float OFF_LIGHT_INTENSITY = 0f;
    private const float AUTO_PICKUP_TOUCH_RADIUS = 1.15f;

    // --- Eventos del Patrón Observer ---
    public static event Action<int> OnAmmoChanged;
    public static event Action<float> OnFlashCooldownStarted;
    public static event Action<int, int> OnKeyPiecesChanged; // Para la puerta de Salida Final
    public static event Action<int, int, int> OnSpecificDoorKeyChanged; // (doorID, collected, required)

    [Header("Controles (New Input System)")]
    public InputActionReference moveAction;
    public InputActionReference lookAction;
    public InputActionReference flashAction;
    public InputActionReference shootAction;
    public InputActionReference interactAction;

    [Header("Interacción con Puertas y Llaves")]
    [Tooltip("Tecla configurable desde el Inspector para abrir puertas desbloqueadas (por defecto E).")]
    public KeyCode interactKey = KeyCode.E;
    [Tooltip("Piezas de llave requeridas por cada puerta cerrada.")]
    public int requiredKeyPieces = 3;

    [Header("Movimiento y Cámara")]
    public float moveSpeed = 5f;
    [Tooltip("Sensibilidad de giro de cámara (se puede conectar directamente al Slider de Mouse Sens de tu menú de pausa).")]
    public float lookSensitivity = 0.15f;
    public Transform playerCamera;
    public bool lockCursorOnPC = true;

    [Header("Mecánica Principal: Destello de Cámara")]
    public Light flashLight;
    public float cameraFlashDuration = 1f;
    public float cameraFlashIntensity = 5f;
    public float flashCooldown = 1f;

    [Header("Combate y Munición")]
    public int ammo = 5;
    public int ammoPerPickup = 3;
    public float gunFlashDuration = 0.08f;
    public float gunFlashIntensity = 7f;
    public float shootRange = 20f;

    [Header("Rangos de Alerta al Enemigo")]
    public float walkNoiseRadius = 4f;
    public float flashAlertRadius = 14f;
    public float gunshotAlertRadius = 25f;

    // Diccionario que guarda cuántas piezas de llave lleva el jugador para cada puerta (doorID -> cantidad)
    private readonly Dictionary<int, int> keysPerDoor = new Dictionary<int, int>();

    private CharacterController controller;
    private float verticalRotation = 0f;
    private float nextFlashTime = 0f;
    private Coroutine lightCoroutine;

    void OnEnable()
    {
        if (moveAction != null) moveAction.action.Enable();
        if (lookAction != null) lookAction.action.Enable();
        if (flashAction != null)
        {
            flashAction.action.Enable();
            flashAction.action.performed += OnFlashPerformed;
        }
        if (shootAction != null)
        {
            shootAction.action.Enable();
            shootAction.action.performed += OnShootPerformed;
        }
        if (interactAction != null)
        {
            interactAction.action.Enable();
            interactAction.action.performed += OnInteractPerformed;
        }
    }

    void OnDisable()
    {
        if (flashAction != null) flashAction.action.performed -= OnFlashPerformed;
        if (shootAction != null) shootAction.action.performed -= OnShootPerformed;
        if (interactAction != null) interactAction.action.performed -= OnInteractPerformed;
    }

    void Start()
    {
        controller = GetComponent<CharacterController>();

#if UNITY_STANDALONE || UNITY_EDITOR
        if (lockCursorOnPC)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
#endif

        if (flashLight != null)
        {
            flashLight.intensity = OFF_LIGHT_INTENSITY;
        }

        OnAmmoChanged?.Invoke(ammo);
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        MoverJugador();
        RotarCamara();
        VerificarRecoleccionPorContacto();
        VerificarTeclaDeInteraccion();
    }

    /// <summary>
    /// Teletransporta al jugador de forma segura al punto de inicio de la zona elegida al empezar un nuevo nivel
    /// (sincronizando físicas de CharacterController en Unity 6) y limpia las llaves del nivel anterior.
    /// </summary>
    public void PrepararJugadorParaNuevoNivel(Vector3 spawnPos, int keysNeededPerDoor)
    {
        if (controller == null) controller = GetComponent<CharacterController>();

        keysPerDoor.Clear();
        requiredKeyPieces = keysNeededPerDoor;

        if (controller != null) controller.enabled = false;
        transform.position = spawnPos;
        Physics.SyncTransforms();
        if (controller != null) controller.enabled = true;

        OnAmmoChanged?.Invoke(ammo);
        OnKeyPiecesChanged?.Invoke(0, requiredKeyPieces);
    }

    /// <summary>
    /// Permite conectar el Slider de "Mouse Sens" de tu Menú de Pausa directamente a este método.
    /// </summary>
    public void SetMouseSensitivity(float newSensitivity)
    {
        lookSensitivity = newSensitivity;
    }

    /// <summary>
    /// Devuelve cuántas piezas de llave lleva recolectadas el jugador para una puerta específica.
    /// </summary>
    public int GetCollectedKeysForDoor(int doorID)
    {
        return keysPerDoor.TryGetValue(doorID, out int count) ? count : 0;
    }

    void MoverJugador()
    {
        if (moveAction == null) return;

        Vector2 inputMove = moveAction.action.ReadValue<Vector2>();
        Vector3 moveDirection = transform.right * inputMove.x + transform.forward * inputMove.y;
        controller.SimpleMove(moveDirection * moveSpeed);

        if (inputMove.sqrMagnitude > MOVEMENT_NOISE_THRESHOLD_SQR)
        {
            AlertarEnemigos(walkNoiseRadius);
        }
    }

    void RotarCamara()
    {
        if (lookAction == null || playerCamera == null) return;

        Vector2 inputLook = lookAction.action.ReadValue<Vector2>() * lookSensitivity;

        verticalRotation -= inputLook.y;
        verticalRotation = Mathf.Clamp(verticalRotation, MIN_VERTICAL_LOOK_ANGLE, MAX_VERTICAL_LOOK_ANGLE);

        playerCamera.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
        transform.Rotate(Vector3.up * inputLook.x);
    }

    void VerificarRecoleccionPorContacto()
    {
        Collider[] nearbyHits = Physics.OverlapSphere(transform.position, AUTO_PICKUP_TOUCH_RADIUS, ~0, QueryTriggerInteraction.Collide);
        foreach (Collider col in nearbyHits)
        {
            ProcesarObjetoRecolectable(col.gameObject);
        }
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        ProcesarObjetoRecolectable(hit.gameObject);
    }

    void ProcesarObjetoRecolectable(GameObject obj)
    {
        if (obj == null || !obj.activeInHierarchy) return;

        if (obj.CompareTag("Ammo"))
        {
            ammo += ammoPerPickup;
            OnAmmoChanged?.Invoke(ammo);

            if (EnemyAndAmmoPoolManager.Instance != null)
            {
                EnemyAndAmmoPoolManager.Instance.ReturnAmmoToPool(obj);
            }
            else
            {
                obj.SetActive(false);
            }
        }
        else if (obj.CompareTag("KeyPiece"))
        {
            KeyPieceItem keyItem = obj.GetComponent<KeyPieceItem>();
            int doorID = (keyItem != null) ? keyItem.targetDoorID : 0;

            if (EnemyAndAmmoPoolManager.Instance != null)
            {
                EnemyAndAmmoPoolManager.Instance.ReturnKeyPieceToPool(obj);
            }
            else
            {
                obj.SetActive(false);
            }

            int currentCount = GetCollectedKeysForDoor(doorID) + 1;
            keysPerDoor[doorID] = currentCount;

            OnSpecificDoorKeyChanged?.Invoke(doorID, currentCount, requiredKeyPieces);

            // Si es la llave de la puerta de Salida Final, actualiza también el evento principal
            if (EnemyAndAmmoPoolManager.Instance != null &&
                EnemyAndAmmoPoolManager.Instance.exitDoor != null &&
                doorID == EnemyAndAmmoPoolManager.Instance.exitDoor.doorID)
            {
                OnKeyPiecesChanged?.Invoke(currentCount, requiredKeyPieces);
            }
        }
    }

    void VerificarTeclaDeInteraccion()
    {
        if (FuePresionadaTeclaConfigurable(interactKey))
        {
            IntentarInteractuarConPuertaCercana();
        }
    }

    private void OnInteractPerformed(InputAction.CallbackContext context)
    {
        if (Time.timeScale <= 0f) return;
        IntentarInteractuarConPuertaCercana();
    }

    /// <summary>
    /// Busca cualquier puerta cercana (intermedia o de salida final) y la abre si ya tienes sus 3 piezas de llave.
    /// </summary>
    public void IntentarInteractuarConPuertaCercana()
    {
        if (EnemyAndAmmoPoolManager.Instance == null) return;

        foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
        {
            if (door != null && door.gameObject.activeInHierarchy)
            {
                if (door.TryInteract(transform.position, this))
                {
                    return;
                }
            }
        }
    }

    bool FuePresionadaTeclaConfigurable(KeyCode keyCode)
    {
        if (Keyboard.current == null) return false;

        string keyName = keyCode.ToString().ToLowerInvariant();
        if (keyName.StartsWith("alpha"))
        {
            keyName = keyName.Replace("alpha", "");
        }

        InputControl control = Keyboard.current.TryGetChildControl(keyName);
        if (control is ButtonControl button)
        {
            return button.wasPressedThisFrame;
        }

        if (keyCode == KeyCode.E)
        {
            return Keyboard.current.eKey.wasPressedThisFrame;
        }

        return false;
    }

    private void OnFlashPerformed(InputAction.CallbackContext context)
    {
        if (Time.timeScale <= 0f) return;

        if (Time.time >= nextFlashTime)
        {
            UsarFlashCamara();
        }
    }

    private void OnShootPerformed(InputAction.CallbackContext context)
    {
        if (Time.timeScale <= 0f) return;

        if (ammo > 0)
        {
            Disparar();
        }
    }

    public void UsarFlashCamara()
    {
        nextFlashTime = Time.time + flashCooldown;
        ActivarDestello(cameraFlashIntensity, cameraFlashDuration);
        AlertarEnemigos(flashAlertRadius);
        OnFlashCooldownStarted?.Invoke(flashCooldown);
    }

    public void Disparar()
    {
        ammo--;
        OnAmmoChanged?.Invoke(ammo);

        ActivarDestello(gunFlashIntensity, gunFlashDuration);

        Ray aimRay = new Ray(playerCamera.position, playerCamera.forward);
        if (Physics.Raycast(aimRay, out RaycastHit hit, shootRange))
        {
            EnemyBlindAI enemy = hit.collider.GetComponent<EnemyBlindAI>();
            if (enemy != null && enemy.gameObject.activeInHierarchy)
            {
                enemy.RecibirDisparo();
            }
        }

        AlertarEnemigos(gunshotAlertRadius);
    }

    void ActivarDestello(float intensity, float duration)
    {
        if (flashLight == null) return;

        if (lightCoroutine != null)
        {
            StopCoroutine(lightCoroutine);
        }
        lightCoroutine = StartCoroutine(RutinaDestello(intensity, duration));
    }

    IEnumerator RutinaDestello(float maxIntensity, float duration)
    {
        flashLight.intensity = maxIntensity;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            flashLight.intensity = Mathf.Lerp(maxIntensity, OFF_LIGHT_INTENSITY, elapsed / duration);
            yield return null;
        }

        flashLight.intensity = OFF_LIGHT_INTENSITY;
    }

    void AlertarEnemigos(float radius)
    {
        Collider[] hits = Physics.OverlapSphere(transform.position, radius);
        foreach (Collider col in hits)
        {
            EnemyBlindAI enemy = col.GetComponent<EnemyBlindAI>();
            if (enemy != null && enemy.gameObject.activeInHierarchy)
            {
                enemy.EscucharEstimulo(transform.position);
            }
        }
    }
}