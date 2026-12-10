using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Controlador en primera persona del jugador basado en el New Input System de Unity.
/// Gestiona desplazamiento, cámara, mecánica principal de destello luminoso, disparo,
/// recolección por contacto, interacción mediante IInteractable y emisión de estímulos a ISensoryListener.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerPrototypeController : MonoBehaviour
{
    #region Constantes

    private const float MIN_VERTICAL_LOOK_ANGLE = -85f;
    private const float MAX_VERTICAL_LOOK_ANGLE = 85f;
    private const float MOVEMENT_NOISE_THRESHOLD_SQR = 0.1f;
    private const float OFF_LIGHT_INTENSITY = 0f;
    private const float AUTO_PICKUP_TOUCH_RADIUS = 1.15f;
    private const string AMMO_TAG = "Ammo";
    private const string KEY_PIECE_TAG = "KeyPiece";
    private const string ALPHA_KEY_PREFIX = "alpha";

    #endregion

    #region Configuración en Inspector

    [Header("Entradas (New Input System)")]
    [Tooltip("Acción de desplazamiento bidimensional (WASD / Joystick).")]
    public InputActionReference moveAction;

    [Tooltip("Acción de rotación de cámara (Mouse / Stick derecho).")]
    public InputActionReference lookAction;

    [Tooltip("Acción para activar el destello de cámara.")]
    public InputActionReference flashAction;

    [Tooltip("Acción para efectuar disparos.")]
    public InputActionReference shootAction;

    [Tooltip("Acción opcional del New Input System para interactuar con puertas.")]
    public InputActionReference interactAction;

    [Header("Interacción con Puertas y Llaves")]
    [Tooltip("Tecla configurable en teclado para interactuar con objetos IInteractable.")]
    public KeyCode interactKey = KeyCode.E;

    [Tooltip("Cantidad de piezas de llave requeridas por puerta cerrada.")]
    public int requiredKeyPieces = 3;

    [Header("Movimiento y Cámara")]
    [Tooltip("Velocidad de desplazamiento lineal en metros por segundo.")]
    public float moveSpeed = 5f;

    [Tooltip("Factor de sensibilidad para la rotación de cámara.")]
    public float lookSensitivity = 0.15f;

    [Tooltip("Transform de la cámara en primera persona vinculada al jugador.")]
    public Transform playerCamera;

    [Tooltip("Bloquea y oculta el cursor al ejecutarse en escritorio o editor.")]
    public bool lockCursorOnPC = true;

    [Header("Mecánica Principal: Destello de Cámara")]
    [Tooltip("Componente Light que genera el destello temporal en la oscuridad.")]
    public Light flashLight;

    [Tooltip("Duración total del desvanecimiento del destello de cámara en segundos.")]
    public float cameraFlashDuration = 1f;

    [Tooltip("Intensidad lumínica máxima del destello de cámara.")]
    public float cameraFlashIntensity = 5f;

    [Tooltip("Tiempo mínimo de espera en segundos entre destellos consecutivos.")]
    public float flashCooldown = 1f;

    [Header("Combate y Munición")]
    [Tooltip("Cantidad actual de munición disponible.")]
    public int ammo = 5;

    [Tooltip("Cantidad de balas otorgadas por cada caja de munición recolectada.")]
    public int ammoPerPickup = 3;

    [Tooltip("Duración en segundos del fogonazo emitido al disparar.")]
    public float gunFlashDuration = 0.08f;

    [Tooltip("Intensidad lumínica máxima del fogonazo de disparo.")]
    public float gunFlashIntensity = 7f;

    [Tooltip("Alcance máximo en metros del Raycast de disparo.")]
    public float shootRange = 20f;

    [Header("Radios de Emisión de Estímulos")]
    [Tooltip("Radio de detección en metros generado por el desplazamiento del jugador.")]
    public float walkNoiseRadius = 4f;

    [Tooltip("Radio de detección en metros generado por el destello de cámara.")]
    public float flashAlertRadius = 14f;

    [Tooltip("Radio de detección en metros generado por el disparo del arma.")]
    public float gunshotAlertRadius = 25f;

    #endregion

    #region Estado Interno

    private readonly Dictionary<int, int> keysPerDoor = new Dictionary<int, int>();

    private CharacterController controller;
    private float verticalRotation = 0f;
    private float nextFlashTime = 0f;
    private Coroutine lightCoroutine;

    #endregion

    #region Ciclo de Vida Unity

    private void OnEnable()
    {
        if (moveAction != null) moveAction.action.Enable();
        if (lookAction != null) lookAction.action.Enable();

        if (flashAction != null)
        {
            flashAction.action.Enable();
            flashAction.action.performed += HandleFlashPerformed;
        }
        if (shootAction != null)
        {
            shootAction.action.Enable();
            shootAction.action.performed += HandleShootPerformed;
        }
        if (interactAction != null)
        {
            interactAction.action.Enable();
            interactAction.action.performed += HandleInteractPerformed;
        }
    }

    private void OnDisable()
    {
        if (flashAction != null) flashAction.action.performed -= HandleFlashPerformed;
        if (shootAction != null) shootAction.action.performed -= HandleShootPerformed;
        if (interactAction != null) interactAction.action.performed -= HandleInteractPerformed;
    }

    private void Start()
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

        GameEvents.RaiseAmmoChanged(ammo);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        ProcessMovement();
        ProcessCameraLook();
        CheckProximityPickups();
        CheckKeyboardInteraction();
    }

    #endregion

    #region API Pública

    /// <summary>
    /// Reposiciona al jugador en la coordenada de inicio del nivel sincronizando las físicas
    /// del CharacterController y reinicia el inventario de piezas de llave.
    /// </summary>
    public void PrepareForNewLevel(Vector3 spawnPosition, int keysNeededPerDoor)
    {
        if (controller == null) controller = GetComponent<CharacterController>();

        keysPerDoor.Clear();
        requiredKeyPieces = keysNeededPerDoor;

        if (controller != null) controller.enabled = false;
        transform.position = spawnPosition;
        Physics.SyncTransforms();
        if (controller != null) controller.enabled = true;

        GameEvents.RaiseAmmoChanged(ammo);
        GameEvents.RaiseExitKeyProgressChanged(0, requiredKeyPieces);
    }

    /// <summary>Actualiza la sensibilidad de giro de cámara (compatible con controles de interfaz).</summary>
    public void SetMouseSensitivity(float newSensitivity)
    {
        lookSensitivity = newSensitivity;
    }

    /// <summary>Devuelve la cantidad de piezas de llave recolectadas para un identificador de puerta.</summary>
    public int GetCollectedKeysForDoor(int doorID)
    {
        return keysPerDoor.TryGetValue(doorID, out int count) ? count : 0;
    }

    /// <summary>Activa el destello principal de cámara y emite el estímulo correspondiente.</summary>
    public void TriggerCameraFlash()
    {
        nextFlashTime = Time.time + flashCooldown;
        TriggerLightPulse(cameraFlashIntensity, cameraFlashDuration);
        EmitStimulus(StimulusType.CameraFlash, flashAlertRadius);
        GameEvents.RaiseFlashCooldownStarted(flashCooldown);
    }

    /// <summary>Consume una unidad de munición, ejecuta el Raycast de disparo y emite un estímulo sonoro.</summary>
    public void FireWeapon()
    {
        ammo--;
        GameEvents.RaiseAmmoChanged(ammo);

        TriggerLightPulse(gunFlashIntensity, gunFlashDuration);

        if (playerCamera != null)
        {
            Ray aimRay = new Ray(playerCamera.position, playerCamera.forward);
            if (Physics.Raycast(aimRay, out RaycastHit hit, shootRange))
            {
                EnemyBlindAI enemy = hit.collider.GetComponent<EnemyBlindAI>();
                if (enemy != null && enemy.gameObject.activeInHierarchy)
                {
                    enemy.TakeShotDamage();
                }
            }
        }

        EmitStimulus(StimulusType.Gunshot, gunshotAlertRadius);
    }

    /// <summary>Busca puertas u objetos IInteractable cercanos e intenta activar el primero válido.</summary>
    public void TryInteractNearby()
    {
        if (EnemyAndAmmoPoolManager.Instance == null) return;

        foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
        {
            if (door != null && door.gameObject.activeInHierarchy && door.TryInteract(transform.position, this))
            {
                return;
            }
        }
    }

    #endregion

    #region Movimiento, Cámara y Recolección

    private void ProcessMovement()
    {
        if (moveAction == null || controller == null) return;

        Vector2 moveInput = moveAction.action.ReadValue<Vector2>();
        Vector3 moveDirection = transform.right * moveInput.x + transform.forward * moveInput.y;
        controller.SimpleMove(moveDirection * moveSpeed);

        if (moveInput.sqrMagnitude > MOVEMENT_NOISE_THRESHOLD_SQR)
        {
            EmitStimulus(StimulusType.Footstep, walkNoiseRadius);
        }
    }

    private void ProcessCameraLook()
    {
        if (lookAction == null || playerCamera == null) return;

        Vector2 lookInput = lookAction.action.ReadValue<Vector2>() * lookSensitivity;
        verticalRotation = Mathf.Clamp(verticalRotation - lookInput.y, MIN_VERTICAL_LOOK_ANGLE, MAX_VERTICAL_LOOK_ANGLE);

        playerCamera.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
        transform.Rotate(Vector3.up * lookInput.x);
    }

    private void CheckProximityPickups()
    {
        Collider[] nearbyHits = Physics.OverlapSphere(transform.position, AUTO_PICKUP_TOUCH_RADIUS, ~0, QueryTriggerInteraction.Collide);
        foreach (Collider col in nearbyHits)
        {
            ProcessCollectible(col.gameObject);
        }
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        ProcessCollectible(hit.gameObject);
    }

    private void ProcessCollectible(GameObject targetObj)
    {
        if (targetObj == null || !targetObj.activeInHierarchy) return;

        if (targetObj.CompareTag(AMMO_TAG))
        {
            ammo += ammoPerPickup;
            GameEvents.RaiseAmmoChanged(ammo);
            GameEvents.RaiseStatusMessage($"Recolectado: Ammo (+{ammoPerPickup})");

            if (EnemyAndAmmoPoolManager.Instance != null)
            {
                EnemyAndAmmoPoolManager.Instance.ReturnAmmoToPool(targetObj);
            }
            else
            {
                targetObj.SetActive(false);
            }
        }
        else if (targetObj.CompareTag(KEY_PIECE_TAG))
        {
            KeyPieceItem keyItem = targetObj.GetComponent<KeyPieceItem>();
            int doorID = (keyItem != null) ? keyItem.targetDoorID : 0;

            if (EnemyAndAmmoPoolManager.Instance != null)
            {
                EnemyAndAmmoPoolManager.Instance.ReturnKeyPieceToPool(targetObj);
            }
            else
            {
                targetObj.SetActive(false);
            }

            string collectedLabel = (keyItem != null && !string.IsNullOrEmpty(keyItem.keyDisplayName)) ? keyItem.keyDisplayName : "Key Piece";
            int updatedCount = GetCollectedKeysForDoor(doorID) + 1;
            keysPerDoor[doorID] = updatedCount;
            GameEvents.RaiseStatusMessage($"Recolectado: {collectedLabel}");

            GameEvents.RaiseDoorKeyProgressChanged(doorID, updatedCount, requiredKeyPieces);

            if (EnemyAndAmmoPoolManager.Instance != null &&
                EnemyAndAmmoPoolManager.Instance.exitDoor != null &&
                doorID == EnemyAndAmmoPoolManager.Instance.exitDoor.doorID)
            {
                GameEvents.RaiseExitKeyProgressChanged(updatedCount, requiredKeyPieces);
            }
        }
    }

    #endregion

    #region Entradas, Iluminación y Emisión Sensorial

    private void CheckKeyboardInteraction()
    {
        if (WasConfigurableKeyPressed(interactKey))
        {
            TryInteractNearby();
        }
    }

    private void HandleInteractPerformed(InputAction.CallbackContext context)
    {
        if (Time.timeScale <= 0f) return;
        TryInteractNearby();
    }

    private void HandleFlashPerformed(InputAction.CallbackContext context)
    {
        if (Time.timeScale <= 0f || Time.time < nextFlashTime) return;
        TriggerCameraFlash();
    }

    private void HandleShootPerformed(InputAction.CallbackContext context)
    {
        if (Time.timeScale <= 0f || ammo <= 0) return;
        FireWeapon();
    }

    private static bool WasConfigurableKeyPressed(KeyCode keyCode)
    {
        if (Keyboard.current == null) return false;

        string keyName = keyCode.ToString().ToLowerInvariant();
        if (keyName.StartsWith(ALPHA_KEY_PREFIX))
        {
            keyName = keyName.Replace(ALPHA_KEY_PREFIX, string.Empty);
        }

        InputControl control = Keyboard.current.TryGetChildControl(keyName);
        if (control is ButtonControl button)
        {
            return button.wasPressedThisFrame;
        }

        return keyCode == KeyCode.E && Keyboard.current.eKey.wasPressedThisFrame;
    }

    private void TriggerLightPulse(float maxIntensity, float duration)
    {
        if (flashLight == null) return;

        if (lightCoroutine != null) StopCoroutine(lightCoroutine);
        lightCoroutine = StartCoroutine(LightFadeRoutine(maxIntensity, duration));
    }

    private IEnumerator LightFadeRoutine(float maxIntensity, float duration)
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

    /// <summary>
    /// Propaga un estímulo tipado a todos los agentes que implementan ISensoryListener dentro del radio indicado.
    /// </summary>
    private void EmitStimulus(StimulusType type, float radius)
    {
        SensoryStimulus stimulus = new SensoryStimulus(transform.position, type, radius);
        Collider[] hits = Physics.OverlapSphere(transform.position, radius);

        foreach (Collider col in hits)
        {
            ISensoryListener listener = col.GetComponent<ISensoryListener>();
            if (listener != null && col.gameObject.activeInHierarchy)
            {
                listener.OnStimulusDetected(stimulus);
            }
        }
    }

    #endregion
}
