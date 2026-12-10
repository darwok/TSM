/// <summary>
/// Catálogo centralizado de identificadores de audio registrados en SoundList.
/// Evita el uso de cadenas literales dispersas en el código y garantiza consistencia
/// entre los scripts de jugabilidad, interfaz y controladores de escena.
/// </summary>
public static class AudioNames
{
    #region Efectos de Sonido del Jugador (SFX)

    /// <summary>Disparo del arma del jugador.</summary>
    public const string PLAYER_SHOT = "PlayerShot";

    /// <summary>Disparo sin munición disponible (clic de recámara vacía).</summary>
    public const string EMPTY_GUN = "EmptyGun";

    /// <summary>Recarga del arma tras recolectar munición.</summary>
    public const string PLAYER_RELOADING = "PlayerReloading";

    /// <summary>Paso individual del jugador durante el desplazamiento.</summary>
    public const string PLAYER_STEPS = "PlayerSteps";

    /// <summary>Destello luminoso de la cámara fotográfica (opcional).</summary>
    public const string CAMERA_FLASH = "CameraFlash";

    #endregion

    #region Efectos de Sonido de Recolección e Interacción (SFX)

    /// <summary>Recolección de una caja de munición.</summary>
    public const string AMMO_PICKUP = "AmmoPickup";

    /// <summary>Recolección de una pieza de llave de puerta intermedia.</summary>
    public const string KEY_PICKUP = "KeyPickup";

    /// <summary>Recolección de una pieza de llave correspondiente a la puerta Exit.</summary>
    public const string EXIT_KEY_PICKUP = "ExitKeyPickup";

    /// <summary>Apertura o interacción exitosa con una puerta.</summary>
    public const string DOOR_INTERACT = "DoorInteract";

    /// <summary>Intento de interacción con una puerta bloqueada o sellada (opcional).</summary>
    public const string DOOR_LOCKED = "DoorLocked";

    /// <summary>Señal sonora al completar todas las llaves de una puerta (opcional).</summary>
    public const string DOOR_UNLOCKED = "DoorUnlocked";

    #endregion

    #region Efectos de Sonido de Enemigos (SFX 3D)

    /// <summary>Paso del enemigo en el espacio 3D (se acelera y eleva el tono al perseguir).</summary>
    public const string ENEMY_STEPS = "EnemySteps";

    /// <summary>Eliminación de un enemigo al recibir un impacto.</summary>
    public const string ENEMY_DEATH = "EnemyDeath";

    #endregion

    #region Efectos de Sonido de Interfaz y Transiciones (SFX)

    /// <summary>Sonido al situar el cursor sobre un botón de interfaz.</summary>
    public const string UI_HOVER = "SFX_UI_Hover";

    /// <summary>Sonido al presionar un botón de interfaz.</summary>
    public const string UI_CLICK = "SFX_UI_Click";

    /// <summary>Efecto o fanfarria reproducida al mostrar el resumen de nivel completado.</summary>
    public const string LEVEL_SUMMARY = "LevelSummary";

    #endregion

    #region Ambiente (Ambience)

    /// <summary>Primera pista ambiental del laboratorio.</summary>
    public const string LAB_AMBIENCE_1 = "LabAmbience1";

    /// <summary>Segunda pista ambiental del laboratorio.</summary>
    public const string LAB_AMBIENCE_2 = "LabAmbience2";

    #endregion

    #region Música de Fondo (BackgroundMusic)

    /// <summary>Música del menú principal.</summary>
    public const string MAIN_MENU_MUSIC = "MainMenuMusic";

    /// <summary>Primera variación de música durante la partida.</summary>
    public const string GAME_MUSIC_1 = "GameMusic1";

    /// <summary>Segunda variación de música durante la partida.</summary>
    public const string GAME_MUSIC_2 = "GameMusic2";

    /// <summary>Primera variación de música en pantalla de victoria.</summary>
    public const string VICTORY_MUSIC_1 = "VictoryMusic1";

    /// <summary>Segunda variación de música en pantalla de victoria.</summary>
    public const string VICTORY_MUSIC_2 = "VictoryMusic2";

    /// <summary>Primera variación de música en pantalla de derrota.</summary>
    public const string LOSE_MUSIC_1 = "LoseMusic1";

    /// <summary>Segunda variación de música en pantalla de derrota.</summary>
    public const string LOSE_MUSIC_2 = "LoseMusic2";

    #endregion
}
