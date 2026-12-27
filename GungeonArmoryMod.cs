using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using UnityEngine;

namespace GungeonArmoryMod
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class GungeonArmoryPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.gungeon.armorymod";
        public const string PluginName = "Gungeon Armory Sandbox";
        public const string PluginVersion = "1.0.8";
        private const string OverrideKey = "GungeonArmoryMod";
        private const KeyCode ToggleKey = KeyCode.F2;
        private const KeyCode SoftCursorKey = KeyCode.F3;
        private const int WindowId = 94821;
        private const int MaxLogLines = 120;
        private const int MaxVisualRows = 100;

        [DllImport("user32.dll")]
        private static extern bool ClipCursor(IntPtr lpRect);

        private enum PickupKind
        {
            All,
            Gun,
            Passive,
            Active
        }

        private class CatalogEntry
        {
            public int Id;
            public string DisplayName;
            public string InternalName;
            public string NormDisplay;
            public string NormInternal;
            public PickupKind Kind;
            public string KindLabel;
            public string Quality;
        }

        private bool m_open = false;
        private bool m_pauseWhenOpen = true;
        private bool m_pausedByUs = false;
        private float m_savedTimeScale = 1f;
        private bool m_savedCursorVisible = false;
        private CursorLockMode m_savedLockState = CursorLockMode.None;
        private bool m_drawSoftCursor = false;
        private List<GameCursorController> m_disabledCursors = new List<GameCursorController>();
        private List<dfInputManager> m_disabledDfInputs = new List<dfInputManager>();
        private bool m_focusConsole = false;
        private int m_tab = 0; // 0 = CONSOLA, 1 = BUSCADOR VISUAL

        private bool m_godMode = false;
        private bool m_infAmmo = false;
        private bool m_autoRevealMap = false;
        private object m_lastDungeon = null;
        private PlayerController m_lastPlayer = null;
        private List<PlayerController> m_inputLockedPlayers = new List<PlayerController>();
        private List<BraveInput> m_disabledBraveInputs = new List<BraveInput>();
        private List<GungeonActions> m_disabledActionSets = new List<GungeonActions>();
        private int m_postCloseGuardFrames = 0;
        private StatModifier m_curseMod = null;

        private bool m_catalogBuilt = false;
        private System.Random m_rng = new System.Random();
        private List<CatalogEntry> m_catalog = new List<CatalogEntry>();
        private Dictionary<int, CatalogEntry> m_catalogById = new Dictionary<int, CatalogEntry>();

        private string m_consoleInput = "";
        private List<string> m_log = new List<string>();
        private List<string> m_history = new List<string>();
        private int m_historyIndex = -1;
        private Vector2 m_logScroll = Vector2.zero;

        private string m_searchQuery = "";
        private PickupKind m_filterKind = PickupKind.All;
        private string m_filterQuality = "ALL";
        private Vector2 m_listScroll = Vector2.zero;

        private Rect m_windowRect = new Rect(40f, 40f, 760f, 540f);
        private bool m_stylesReady = false;
        private Texture2D m_texBg;
        private Texture2D m_texPanel;
        private Texture2D m_texHeader;
        private Texture2D m_texGold;
        private Texture2D m_texRed;
        private Texture2D m_texRedHover;
        private Texture2D m_texBorder;
        private Texture2D m_texInput;
        private GUIStyle m_windowStyle;
        private GUIStyle m_headerStyle;
        private GUIStyle m_panelStyle;
        private GUIStyle m_btnStyle;
        private GUIStyle m_btnActiveStyle;
        private GUIStyle m_btnRedStyle;
        private GUIStyle m_labelStyle;
        private GUIStyle m_mutedStyle;
        private GUIStyle m_logStyle;
        private GUIStyle m_inputStyle;

        private void Awake()
        {
            Logger.LogInfo(string.Format("{0} v{1} cargado. Pulsa {2} dentro del juego.", PluginName, PluginVersion, ToggleKey));
            AddLog(string.Format("=== {0} v{1} ===", PluginName, PluginVersion));
            AddLog("Pulsa F2 para abrir/cerrar. Escribe 'help' para ver los comandos.");
        }

        private void OnDestroy()
        {
            ClosePanel();
            ReleaseLockedPlayers();
            DestroyTex(m_texBg);
            DestroyTex(m_texPanel);
            DestroyTex(m_texHeader);
            DestroyTex(m_texGold);
            DestroyTex(m_texRed);
            DestroyTex(m_texRedHover);
            DestroyTex(m_texBorder);
            DestroyTex(m_texInput);
        }

        private static void DestroyTex(Texture2D t)
        {
            if (t != null)
            {
                UnityEngine.Object.Destroy(t);
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(ToggleKey))
            {
                if (m_open)
                {
                    ClosePanel();
                }
                else
                {
                    OpenPanel();
                }
            }
            else if (m_open && Input.GetKeyDown(KeyCode.Escape))
            {
                ClosePanel();
            }
            else if (m_open && Input.GetKeyDown(SoftCursorKey))
            {
                m_drawSoftCursor = !m_drawSoftCursor;
            }

            if (m_open)
            {
                EnforceCursorFree();
                EnforceGameInputLocked();
            }
            else if (m_postCloseGuardFrames > 0)
            {
                FlushAllGameInputs(true);
                if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1))
                {
                    m_postCloseGuardFrames--;
                }
                if (m_postCloseGuardFrames <= 0)
                {
                    ReleaseLockedPlayers();
                }
            }

            if (m_autoRevealMap && GameManager.HasInstance && GameManager.Instance != null)
            {
                object curDungeon = GameManager.Instance.Dungeon;
                if (curDungeon != null && curDungeon != m_lastDungeon && Minimap.HasInstance && Minimap.Instance != null)
                {
                    m_lastDungeon = curDungeon;
                    RevealMap(true);
                }
            }

            PlayerController player = GetPlayer();
            if (player != null)
            {
                if (player != m_lastPlayer)
                {
                    m_lastPlayer = player;
                    ApplyPersistentCheats(player);
                }
                else
                {
                    if (m_godMode && player.healthHaver != null)
                    {
                        player.healthHaver.IsVulnerable = false;
                        player.healthHaver.PreventAllDamage = true;
                    }
                    if (m_infAmmo)
                    {
                        if (player.InfiniteAmmo != null && !player.InfiniteAmmo.HasOverride(OverrideKey))
                        {
                            player.InfiniteAmmo.SetOverride(OverrideKey, true, null);
                        }
                        KeepWeaponsFull(player);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (m_open)
            {
                EnforceCursorFree();
                FlushAllGameInputs(true);
            }
            else if (m_postCloseGuardFrames > 0)
            {
                FlushAllGameInputs(true);
            }
            if (m_infAmmo)
            {
                PlayerController player = GetPlayer();
                if (player != null)
                {
                    KeepWeaponsFull(player);
                }
            }
        }

        private void ReleaseWin32Clip()
        {
            try
            {
                ClipCursor(IntPtr.Zero);
            }
            catch
            {
            }
        }

        private void EnforceCursorFree()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ReleaseWin32Clip();

            GameCursorController[] cursors = UnityEngine.Object.FindObjectsOfType<GameCursorController>();
            for (int i = 0; i < cursors.Length; i++)
            {
                GameCursorController cc = cursors[i];
                if (cc != null && cc.enabled)
                {
                    try { cc.ToggleClip(false); } catch { }
                    cc.enabled = false;
                    if (!m_disabledCursors.Contains(cc))
                    {
                        m_disabledCursors.Add(cc);
                    }
                }
            }
        }

        private void UnlockCursorForMod()
        {
            m_disabledCursors.Clear();
            m_disabledDfInputs.Clear();

            try
            {
                if (GameCursorController.CursorOverride != null)
                {
                    GameCursorController.CursorOverride.SetOverride(OverrideKey, true, null);
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("CursorOverride fallo: " + ex.Message);
            }

            GameCursorController[] cursors = UnityEngine.Object.FindObjectsOfType<GameCursorController>();
            for (int i = 0; i < cursors.Length; i++)
            {
                GameCursorController cc = cursors[i];
                if (cc != null && cc.enabled)
                {
                    try { cc.ToggleClip(false); } catch { }
                    cc.enabled = false;
                    m_disabledCursors.Add(cc);
                }
            }

            dfInputManager[] dfInputs = UnityEngine.Object.FindObjectsOfType<dfInputManager>();
            for (int i = 0; i < dfInputs.Length; i++)
            {
                dfInputManager dim = dfInputs[i];
                if (dim != null && dim.enabled)
                {
                    dim.UseMouse = false;
                    dim.enabled = false;
                    m_disabledDfInputs.Add(dim);
                }
            }

            ReleaseWin32Clip();
            try { Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); } catch { }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            Logger.LogInfo(string.Format("Cursor liberado: {0} GameCursorController y {1} dfInputManager pausados.", m_disabledCursors.Count, m_disabledDfInputs.Count));
        }

        private void LockPlayerInput(PlayerController p)
        {
            if (p == null)
            {
                return;
            }
            try
            {
                p.SetInputOverride(OverrideKey);
                p.SuppressThisClick = true;
                p.WasPausedThisFrame = true;
                if (!m_inputLockedPlayers.Contains(p))
                {
                    m_inputLockedPlayers.Add(p);
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("SetInputOverride fallo: " + ex.Message);
            }
        }

        private void CeasePlayerWeapons(PlayerController p)
        {
            if (p == null)
            {
                return;
            }
            try
            {
                Gun g = p.CurrentGun;
                if (g != null && (g.IsFiring || g.IsCharging))
                {
                    g.CeaseAttack(false, null);
                }
                Gun g2 = p.CurrentSecondaryGun;
                if (g2 != null && (g2.IsFiring || g2.IsCharging))
                {
                    g2.CeaseAttack(false, null);
                }
            }
            catch
            {
            }
        }

        private void EnforceGameInputLocked()
        {
            bool lockedAny = false;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.AllPlayers != null)
            {
                PlayerController[] players = GameManager.Instance.AllPlayers;
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] != null)
                    {
                        LockPlayerInput(players[i]);
                        lockedAny = true;
                    }
                }
            }
            if (!lockedAny)
            {
                PlayerController primary = GetPlayer();
                if (primary != null)
                {
                    LockPlayerInput(primary);
                }
            }

            BraveInput[] inputs = UnityEngine.Object.FindObjectsOfType<BraveInput>();
            for (int i = 0; i < inputs.Length; i++)
            {
                BraveInput bi = inputs[i];
                if (bi == null)
                {
                    continue;
                }
                try { bi.Flush(); } catch { }
                GungeonActions actions = null;
                try { actions = bi.ActiveActions; } catch { }
                if (actions != null)
                {
                    try { actions.ClearInputState(); } catch { }
                    if (actions.Enabled)
                    {
                        actions.Enabled = false;
                        if (!m_disabledActionSets.Contains(actions))
                        {
                            m_disabledActionSets.Add(actions);
                        }
                    }
                }
                if (bi.enabled)
                {
                    bi.enabled = false;
                    if (!m_disabledBraveInputs.Contains(bi))
                    {
                        m_disabledBraveInputs.Add(bi);
                    }
                }
            }

            FlushAllGameInputs(true);
        }

        private void FlushAllGameInputs(bool suppressClick)
        {
            try { BraveInput.FlushAll(); } catch { }
            try
            {
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.Shoot);
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.Blank);
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.UseItem);
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.Reload);
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.DodgeRoll);
                BraveInput.ConsumeAllAcrossInstances(GungeonActions.GungeonActionType.Interact);
            }
            catch
            {
            }

            for (int i = 0; i < m_disabledActionSets.Count; i++)
            {
                GungeonActions actions = m_disabledActionSets[i];
                if (actions != null)
                {
                    try { actions.ClearInputState(); } catch { }
                }
            }

            if (suppressClick)
            {
                bool touchedAny = false;
                if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.AllPlayers != null)
                {
                    PlayerController[] players = GameManager.Instance.AllPlayers;
                    for (int i = 0; i < players.Length; i++)
                    {
                        PlayerController p = players[i];
                        if (p != null)
                        {
                            try
                            {
                                p.SuppressThisClick = true;
                                p.WasPausedThisFrame = true;
                                touchedAny = true;
                            }
                            catch
                            {
                            }
                        }
                    }
                }
                if (!touchedAny)
                {
                    PlayerController primary = GetPlayer();
                    if (primary != null)
                    {
                        try
                        {
                            primary.SuppressThisClick = true;
                            primary.WasPausedThisFrame = true;
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        private void ReleaseLockedPlayers()
        {
            for (int i = 0; i < m_inputLockedPlayers.Count; i++)
            {
                PlayerController p = m_inputLockedPlayers[i];
                if (p != null)
                {
                    try
                    {
                        p.SuppressThisClick = true;
                        p.WasPausedThisFrame = true;
                        p.ClearInputOverride(OverrideKey);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning("ClearInputOverride fallo: " + ex.Message);
                    }
                }
            }
            m_inputLockedPlayers.Clear();
            m_postCloseGuardFrames = 0;
        }

        private void OpenPanel()
        {
            m_open = true;
            m_postCloseGuardFrames = 0;
            m_focusConsole = (m_tab == 0);
            m_savedLockState = Cursor.lockState;
            m_savedCursorVisible = Cursor.visible;
            UnlockCursorForMod();

            EnsureCatalog();

            bool ceasedAny = false;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.AllPlayers != null)
            {
                PlayerController[] players = GameManager.Instance.AllPlayers;
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] != null)
                    {
                        CeasePlayerWeapons(players[i]);
                        ceasedAny = true;
                    }
                }
            }
            if (!ceasedAny)
            {
                PlayerController primary = GetPlayer();
                if (primary != null)
                {
                    CeasePlayerWeapons(primary);
                }
            }

            EnforceGameInputLocked();

            if (m_pauseWhenOpen)
            {
                m_savedTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                m_pausedByUs = true;
            }
        }

        private void ClosePanel()
        {
            if (!m_open && !m_pausedByUs && m_inputLockedPlayers.Count == 0 && m_disabledCursors.Count == 0 && m_disabledDfInputs.Count == 0 && m_disabledBraveInputs.Count == 0 && m_disabledActionSets.Count == 0)
            {
                return;
            }

            m_open = false;

            FlushAllGameInputs(true);

            try
            {
                if (GameCursorController.CursorOverride != null)
                {
                    GameCursorController.CursorOverride.RemoveOverride(OverrideKey);
                }
            }
            catch
            {
            }

            for (int i = 0; i < m_disabledCursors.Count; i++)
            {
                GameCursorController cc = m_disabledCursors[i];
                if (cc != null)
                {
                    cc.enabled = true;
                }
            }
            m_disabledCursors.Clear();

            for (int i = 0; i < m_disabledDfInputs.Count; i++)
            {
                dfInputManager dim = m_disabledDfInputs[i];
                if (dim != null)
                {
                    dim.UseMouse = true;
                    dim.enabled = true;
                }
            }
            m_disabledDfInputs.Clear();

            for (int i = 0; i < m_disabledActionSets.Count; i++)
            {
                GungeonActions actions = m_disabledActionSets[i];
                if (actions != null)
                {
                    try { actions.ClearInputState(); } catch { }
                    actions.Enabled = true;
                }
            }
            m_disabledActionSets.Clear();

            for (int i = 0; i < m_disabledBraveInputs.Count; i++)
            {
                BraveInput bi = m_disabledBraveInputs[i];
                if (bi != null)
                {
                    try { bi.Flush(); } catch { }
                    bi.enabled = true;
                }
            }
            m_disabledBraveInputs.Clear();

            FlushAllGameInputs(true);

            if (m_inputLockedPlayers.Count > 0)
            {
                m_postCloseGuardFrames = 4;
            }
            else
            {
                m_postCloseGuardFrames = 0;
            }

            if (m_pausedByUs)
            {
                Time.timeScale = m_savedTimeScale;
                m_pausedByUs = false;
            }

            Cursor.lockState = m_savedLockState;
            Cursor.visible = m_savedCursorVisible;
        }

        private void ApplyPersistentCheats(PlayerController player)
        {
            if (player == null)
            {
                return;
            }

            if (player.healthHaver != null)
            {
                if (m_godMode)
                {
                    player.healthHaver.IsVulnerable = false;
                    player.healthHaver.PreventAllDamage = true;
                }
                else
                {
                    player.healthHaver.IsVulnerable = true;
                    player.healthHaver.PreventAllDamage = false;
                }
            }

            if (player.InfiniteAmmo != null)
            {
                if (m_infAmmo)
                {
                    player.InfiniteAmmo.SetOverride(OverrideKey, true, null);
                }
                else
                {
                    player.InfiniteAmmo.RemoveOverride(OverrideKey);
                }
            }
        }

        private static PlayerController GetPlayer()
        {
            if (!GameManager.HasInstance || GameManager.Instance == null)
            {
                return null;
            }
            return GameManager.Instance.PrimaryPlayer;
        }

        private void EnsureCatalog()
        {
            if (m_catalogBuilt)
            {
                return;
            }
            if (!PickupObjectDatabase.HasInstance || PickupObjectDatabase.Instance == null)
            {
                return;
            }
            List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
            if (objects == null || objects.Count == 0)
            {
                return;
            }

            m_catalog.Clear();
            m_catalogById.Clear();

            for (int i = 0; i < objects.Count; i++)
            {
                PickupObject po = objects[i];
                if (po == null)
                {
                    continue;
                }

                PickupKind kind;
                string kindLabel;
                if (po is Gun)
                {
                    kind = PickupKind.Gun;
                    kindLabel = "Arma";
                }
                else if (po is PlayerItem)
                {
                    kind = PickupKind.Active;
                    kindLabel = "Activo";
                }
                else if (po is PassiveItem)
                {
                    kind = PickupKind.Passive;
                    kindLabel = "Pasivo";
                }
                else
                {
                    continue;
                }

                string display = null;
                try
                {
                    display = po.EncounterNameOrDisplayName;
                }
                catch
                {
                }
                if (string.IsNullOrEmpty(display))
                {
                    try
                    {
                        display = po.DisplayName;
                    }
                    catch
                    {
                    }
                }
                string internalName = (po.gameObject != null) ? po.gameObject.name : ("id_" + po.PickupObjectId);
                if (string.IsNullOrEmpty(display))
                {
                    display = internalName;
                }

                CatalogEntry entry = new CatalogEntry();
                entry.Id = po.PickupObjectId;
                entry.DisplayName = display.Trim();
                entry.InternalName = internalName.Trim();
                entry.NormDisplay = Normalize(entry.DisplayName);
                entry.NormInternal = Normalize(entry.InternalName);
                entry.Kind = kind;
                entry.KindLabel = kindLabel;
                entry.Quality = FormatQuality(po.quality);

                m_catalog.Add(entry);
                if (!m_catalogById.ContainsKey(entry.Id))
                {
                    m_catalogById.Add(entry.Id, entry);
                }
            }

            m_catalog.Sort(delegate(CatalogEntry a, CatalogEntry b)
            {
                int qCmp = QualityRank(b.Quality).CompareTo(QualityRank(a.Quality));
                if (qCmp != 0) return qCmp;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            m_catalogBuilt = true;
            AddLog(string.Format("Catálogo indexado: {0} armas/objetos listos.", m_catalog.Count));
        }

        private static string FormatQuality(PickupObject.ItemQuality q)
        {
            switch (q)
            {
                case PickupObject.ItemQuality.S: return "S";
                case PickupObject.ItemQuality.A: return "A";
                case PickupObject.ItemQuality.B: return "B";
                case PickupObject.ItemQuality.C: return "C";
                case PickupObject.ItemQuality.D: return "D";
                default: return "Otra";
            }
        }

        private static int QualityRank(string q)
        {
            if (q == "S") return 5;
            if (q == "A") return 4;
            if (q == "B") return 3;
            if (q == "C") return 2;
            if (q == "D") return 1;
            return 0;
        }

        private static string Normalize(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return "";
            }
            string decomposed = input.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(decomposed.Length);
            for (int i = 0; i < decomposed.Length; i++)
            {
                char ch = decomposed[i];
                UnicodeCategory uc = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (uc == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
                else if (ch == ' ' || ch == '_' || ch == '-' || ch == '+')
                {
                    sb.Append(' ');
                }
            }
            // Colapsar espacios múltiples
            StringBuilder outSb = new StringBuilder(sb.Length);
            bool lastSpace = false;
            for (int i = 0; i < sb.Length; i++)
            {
                char ch = sb[i];
                if (ch == ' ')
                {
                    if (!lastSpace && outSb.Length > 0)
                    {
                        outSb.Append(' ');
                    }
                    lastSpace = true;
                }
                else
                {
                    outSb.Append(ch);
                    lastSpace = false;
                }
            }
            return outSb.ToString().Trim();
        }

        private List<CatalogEntry> ResolvePickups(string query)
        {
            EnsureCatalog();
            List<CatalogEntry> result = new List<CatalogEntry>();
            if (string.IsNullOrEmpty(query))
            {
                return result;
            }
            string trimmed = query.Trim();

            int idVal;
            if (int.TryParse(trimmed, out idVal))
            {
                if (m_catalogById.ContainsKey(idVal))
                {
                    result.Add(m_catalogById[idVal]);
                    return result;
                }
                PickupObject rawPo = PickupObjectDatabase.GetById(idVal);
                if (rawPo != null)
                {
                    CatalogEntry fallback = new CatalogEntry();
                    fallback.Id = rawPo.PickupObjectId;
                    fallback.DisplayName = (rawPo.gameObject != null) ? rawPo.gameObject.name : ("id_" + idVal);
                    fallback.InternalName = fallback.DisplayName;
                    fallback.Kind = (rawPo is Gun) ? PickupKind.Gun : ((rawPo is PlayerItem) ? PickupKind.Active : PickupKind.Passive);
                    fallback.KindLabel = (fallback.Kind == PickupKind.Gun) ? "Arma" : ((fallback.Kind == PickupKind.Active) ? "Activo" : "Pasivo");
                    fallback.Quality = FormatQuality(rawPo.quality);
                    result.Add(fallback);
                }
                return result;
            }

            string norm = Normalize(trimmed);
            if (norm.Length == 0)
            {
                return result;
            }

            string compact = norm.Replace(" ", "");
            List<CatalogEntry> exact = new List<CatalogEntry>();
            List<CatalogEntry> prefix = new List<CatalogEntry>();
            List<CatalogEntry> contains = new List<CatalogEntry>();

            for (int i = 0; i < m_catalog.Count; i++)
            {
                CatalogEntry e = m_catalog[i];
                string cd = e.NormDisplay.Replace(" ", "");
                string ci = e.NormInternal.Replace(" ", "");

                if (e.NormDisplay == norm || e.NormInternal == norm || cd == compact || ci == compact)
                {
                    exact.Add(e);
                }
                else if (e.NormDisplay.StartsWith(norm) || e.NormInternal.StartsWith(norm) || cd.StartsWith(compact) || ci.StartsWith(compact))
                {
                    prefix.Add(e);
                }
                else if (e.NormDisplay.Contains(norm) || e.NormInternal.Contains(norm) || cd.Contains(compact) || ci.Contains(compact))
                {
                    contains.Add(e);
                }
            }

            if (exact.Count > 0) return exact;
            if (prefix.Count > 0) return prefix;
            return contains;
        }

        private void AddLog(string msg)
        {
            if (m_log.Count >= MaxLogLines)
            {
                m_log.RemoveAt(0);
            }
            m_log.Add(msg);
            m_logScroll.y = float.MaxValue;
        }

        private void ExecuteCommand(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }
            string line = raw.Trim();
            if (line.Length == 0)
            {
                return;
            }

            m_history.Add(line);
            m_historyIndex = -1;
            AddLog("> " + line);
            FlushAllGameInputs(true);

            string[] tokens = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                return;
            }
            string cmd = tokens[0].ToLowerInvariant();
            string argsRest = (line.Length > cmd.Length) ? line.Substring(cmd.Length).Trim() : "";

            if (cmd == "help" || cmd == "?")
            {
                AddLog("Comandos:");
                AddLog("  give <nombre|id> [cant]   - Entrega el arma/objeto (1..20)");
                AddLog("  spawn <nombre|id> [cant]  - Suelta el arma/objeto en el suelo");
                AddLog("  list [texto] / search <t> - Busca coincidencias en el catalogo");
                AddLog("  ammo                      - Rellena toda la municion");
                AddLog("  infammo [on|off]          - Alterna municion infinita");
                AddLog("  god [on|off]              - Alterna modo dios (sin dano)");
                AddLog("  heal                      - Cura toda la salud");
                AddLog("  armor <n> | keys <n> | money <n> | blanks <n>");
                AddLog("  inv / equipo / items      - Lista armas, objetos, recursos y maldicion");
                AddLog("  cleanse / purify          - Deja la maldicion en 0 (y quita Lord of the Jammed)");
                AddLog("  curse [0|-n|+n|valor]     - Consulta, suma, resta o fija puntos de maldicion");
                AddLog("  pack [clear]              - Da un pack aleatorio (S/A/B/C + recursos)");
                AddLog("  map [on|off]              - Revela el mapa (o auto-revelado en cada piso)");
                AddLog("  clear [guns|items|all]    - Limpia inventario");
                return;
            }

            if (cmd == "map" || cmd == "reveal")
            {
                if (argsRest.Length == 0)
                {
                    RevealMap(false);
                }
                else
                {
                    m_autoRevealMap = ParseToggle(argsRest, !m_autoRevealMap);
                    if (m_autoRevealMap)
                    {
                        m_lastDungeon = (GameManager.HasInstance && GameManager.Instance != null) ? (object)GameManager.Instance.Dungeon : null;
                        RevealMap(false);
                        AddLog("Auto-revelar mapas: ON");
                    }
                    else
                    {
                        AddLog("Auto-revelar mapas: OFF");
                    }
                }
                return;
            }

            if (cmd == "list" || cmd == "search" || cmd == "find")
            {
                EnsureCatalog();
                List<CatalogEntry> matches = (argsRest.Length == 0) ? m_catalog : ResolvePickups(argsRest);
                if (matches.Count == 0)
                {
                    AddLog("Sin coincidencias para: " + argsRest);
                    return;
                }
                int show = Math.Min(20, matches.Count);
                AddLog(string.Format("Mostrando {0} de {1} resultado(s):", show, matches.Count));
                for (int i = 0; i < show; i++)
                {
                    CatalogEntry e = matches[i];
                    AddLog(string.Format("  [{0}] {1} ({2} · {3})", e.Id, e.DisplayName, e.KindLabel, e.Quality));
                }
                return;
            }

            PlayerController player = GetPlayer();
            if (player == null)
            {
                AddLog("No hay jugador activo. Entra en una partida o en la Brecha.");
                return;
            }

            if (cmd == "give" || cmd == "spawn")
            {
                if (argsRest.Length == 0)
                {
                    AddLog("Uso: " + cmd + " <nombre|id> [cantidad]");
                    return;
                }
                int count = 1;
                string target = argsRest;
                string[] argParts = argsRest.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (argParts.Length >= 2)
                {
                    int parsedCount;
                    if (int.TryParse(argParts[argParts.Length - 1], out parsedCount))
                    {
                        count = Math.Max(1, Math.Min(20, parsedCount));
                        target = string.Join(" ", argParts, 0, argParts.Length - 1).Trim();
                    }
                }

                List<CatalogEntry> found = ResolvePickups(target);
                if (found.Count == 0)
                {
                    AddLog("No se encontro: " + target);
                    return;
                }
                if (found.Count > 1)
                {
                    int show = Math.Min(12, found.Count);
                    AddLog(string.Format("Hay {0} coincidencias para '{1}'. Usa el ID:", found.Count, target));
                    for (int i = 0; i < show; i++)
                    {
                        CatalogEntry e = found[i];
                        AddLog(string.Format("  [{0}] {1} ({2} · {3})", e.Id, e.DisplayName, e.KindLabel, e.Quality));
                    }
                    return;
                }

                CatalogEntry chosen = found[0];
                if (cmd == "give")
                {
                    GiveById(player, chosen.Id, chosen.DisplayName, count);
                }
                else
                {
                    SpawnById(player, chosen.Id, chosen.DisplayName, count);
                }
                return;
            }

            if (cmd == "ammo")
            {
                RefillAmmo(player);
                return;
            }

            if (cmd == "infammo")
            {
                bool next = ParseToggle(argsRest, !m_infAmmo);
                SetInfAmmo(player, next);
                return;
            }

            if (cmd == "god")
            {
                bool next = ParseToggle(argsRest, !m_godMode);
                SetGodMode(player, next);
                return;
            }

            if (cmd == "heal")
            {
                HealPlayer(player);
                return;
            }

            if (cmd == "armor")
            {
                int amt = ParseAmount(argsRest, 2);
                AddArmor(player, amt);
                return;
            }

            if (cmd == "keys")
            {
                int amt = ParseAmount(argsRest, 10);
                AddKeys(player, amt);
                return;
            }

            if (cmd == "money" || cmd == "gold" || cmd == "shells")
            {
                int amt = ParseAmount(argsRest, 500);
                AddMoney(player, amt);
                return;
            }

            if (cmd == "blanks")
            {
                int amt = ParseAmount(argsRest, 5);
                AddBlanks(player, amt);
                return;
            }

            if (cmd == "clear")
            {
                string mode = (argsRest.Length == 0) ? "all" : argsRest.ToLowerInvariant();
                ClearInventory(player, mode);
                return;
            }

            if (cmd == "inv" || cmd == "inventory" || cmd == "equipo" || cmd == "items")
            {
                ShowInventory(player);
                return;
            }

            if (cmd == "pack" || cmd == "kit" || cmd == "random" || cmd == "loadout")
            {
                bool clearFirst = (argsRest.ToLowerInvariant() == "clear");
                GiveRandomPack(player, clearFirst);
                return;
            }

            if (cmd == "cleanse" || cmd == "purify" || cmd == "purificar" || cmd == "uncurse")
            {
                SetCurseTo(player, 0f);
                return;
            }

            if (cmd == "curse" || cmd == "maldicion")
            {
                HandleCurseCommand(player, argsRest);
                return;
            }

            AddLog("Comando desconocido: " + cmd + ". Escribe 'help'.");
        }

        private static bool ParseToggle(string arg, bool defaultNext)
        {
            if (string.IsNullOrEmpty(arg)) return defaultNext;
            string low = arg.Trim().ToLowerInvariant();
            if (low == "on" || low == "1" || low == "true" || low == "si") return true;
            if (low == "off" || low == "0" || low == "false" || low == "no") return false;
            return defaultNext;
        }

        private static int ParseAmount(string arg, int fallback)
        {
            int val;
            if (!string.IsNullOrEmpty(arg) && int.TryParse(arg.Trim(), out val))
            {
                return Math.Max(-9999, Math.Min(99999, val));
            }
            return fallback;
        }

        private void GiveById(PlayerController player, int id, string label, int count)
        {
            if (player == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }
            PickupObject po = PickupObjectDatabase.GetById(id);
            if (po == null || po.gameObject == null)
            {
                AddLog(string.Format("Error: ID {0} no encontrado en PickupObjectDatabase.", id));
                return;
            }
            try
            {
                for (int i = 0; i < count; i++)
                {
                    LootEngine.GivePrefabToPlayer(po.gameObject, player);
                }
                AddLog(string.Format("Entregado: [{0}] {1} x{2}", id, label, count));
            }
            catch (Exception ex)
            {
                AddLog("Error al entregar: " + ex.Message);
                Logger.LogError(ex);
            }
        }

        private void SpawnById(PlayerController player, int id, string label, int count)
        {
            if (player == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }
            PickupObject po = PickupObjectDatabase.GetById(id);
            if (po == null || po.gameObject == null)
            {
                AddLog(string.Format("Error: ID {0} no encontrado en PickupObjectDatabase.", id));
                return;
            }
            try
            {
                Vector3 pos = player.CenterPosition;
                for (int i = 0; i < count; i++)
                {
                    LootEngine.SpawnItem(po.gameObject, pos, Vector2.up, 1.5f, false, true, false);
                }
                AddLog(string.Format("Soltado en el suelo: [{0}] {1} x{2}", id, label, count));
            }
            catch (Exception ex)
            {
                AddLog("Error al soltar: " + ex.Message);
                Logger.LogError(ex);
            }
        }

        private void KeepWeaponsFull(PlayerController player)
        {
            if (player == null || player.inventory == null || player.inventory.AllGuns == null)
            {
                return;
            }
            List<Gun> guns = player.inventory.AllGuns;
            for (int i = 0; i < guns.Count; i++)
            {
                Gun g = guns[i];
                if (g == null || g.LocalInfiniteAmmo)
                {
                    continue;
                }
                int max = g.AdjustedMaxAmmo;
                if (max > 0 && g.CurrentAmmo < max)
                {
                    int lost = max - g.CurrentAmmo;
                    g.CurrentAmmo = max;
                    if (g.ClipCapacity > 0 && g.ClipShotsRemaining < g.ClipCapacity)
                    {
                        g.ClipShotsRemaining = Math.Min(g.ClipCapacity, g.ClipShotsRemaining + lost);
                    }
                    if (g.OnAmmoChanged != null)
                    {
                        try { g.OnAmmoChanged(player, g); } catch { }
                    }
                }
            }
        }

        private void RefillAmmo(PlayerController player)
        {
            if (player.inventory == null || player.inventory.AllGuns == null)
            {
                return;
            }
            List<Gun> guns = player.inventory.AllGuns;
            int filled = 0;
            for (int i = 0; i < guns.Count; i++)
            {
                Gun g = guns[i];
                if (g != null && !g.LocalInfiniteAmmo && g.AdjustedMaxAmmo > 0)
                {
                    g.CurrentAmmo = g.AdjustedMaxAmmo;
                    if (g.ClipCapacity > 0)
                    {
                        g.ClipShotsRemaining = g.ClipCapacity;
                    }
                    if (g.OnAmmoChanged != null)
                    {
                        try { g.OnAmmoChanged(player, g); } catch { }
                    }
                    filled++;
                }
            }
            AddLog(string.Format("Municion rellenada en {0} arma(s).", filled));
        }

        private void SetInfAmmo(PlayerController player, bool on)
        {
            m_infAmmo = on;
            if (player.InfiniteAmmo != null)
            {
                if (on) player.InfiniteAmmo.SetOverride(OverrideKey, true, null);
                else player.InfiniteAmmo.RemoveOverride(OverrideKey);
            }
            if (on)
            {
                KeepWeaponsFull(player);
            }
            AddLog("Municion infinita: " + (on ? "ON" : "OFF"));
        }

        private void SetGodMode(PlayerController player, bool on)
        {
            m_godMode = on;
            if (player.healthHaver != null)
            {
                player.healthHaver.IsVulnerable = !on;
                player.healthHaver.PreventAllDamage = on;
            }
            AddLog("Modo dios: " + (on ? "ON" : "OFF"));
        }

        private void HealPlayer(PlayerController player)
        {
            if (player.healthHaver != null)
            {
                player.healthHaver.FullHeal();
                AddLog("Salud restaurada al maximo.");
            }
        }

        private void RevealMap(bool silent)
        {
            if (!Minimap.HasInstance || Minimap.Instance == null)
            {
                if (!silent)
                {
                    AddLog("No hay minimapa activo en esta zona.");
                }
                return;
            }
            try
            {
                Minimap.Instance.RevealAllRooms(true);
                AddLog("Mapa completo revelado (incluidas salas secretas).");
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    AddLog("Error al revelar el mapa: " + ex.Message);
                }
                Logger.LogError(ex);
            }
        }

        private void AddArmor(PlayerController player, int amt)
        {
            if (player.healthHaver != null)
            {
                float next = Math.Max(0f, player.healthHaver.Armor + amt);
                player.healthHaver.Armor = next;
                AddLog(string.Format("Armadura actual: {0}", next));
            }
        }

        private void AddKeys(PlayerController player, int amt)
        {
            if (player.carriedConsumables != null)
            {
                int next = Math.Max(0, player.carriedConsumables.KeyBullets + amt);
                player.carriedConsumables.KeyBullets = next;
                AddLog(string.Format("Llaves actuales: {0}", next));
            }
        }

        private void AddMoney(PlayerController player, int amt)
        {
            if (player.carriedConsumables != null)
            {
                int next = Math.Max(0, player.carriedConsumables.Currency + amt);
                player.carriedConsumables.Currency = next;
                AddLog(string.Format("Casquillos ($) actuales: {0}", next));
            }
        }

        private void AddBlanks(PlayerController player, int amt)
        {
            int next = Math.Max(0, player.Blanks + amt);
            player.Blanks = next;
            AddLog(string.Format("Fogueos actuales: {0}", next));
        }

        private void HandleCurseCommand(PlayerController player, string argsRest)
        {
            if (player == null || player.stats == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }

            if (string.IsNullOrEmpty(argsRest))
            {
                float cur = player.stats.GetStatValue(PlayerStats.StatType.Curse);
                int totalInt = PlayerStats.GetTotalCurse();
                AddLog(string.Format("Maldicion actual: {0} (total equipo: {1}). Uso: curse 0 | curse -2 | curse +1 | cleanse", cur.ToString("0.##", CultureInfo.InvariantCulture), totalInt));
                return;
            }

            string tok = argsRest.Trim().ToLowerInvariant().Replace(',', '.');
            if (tok == "clear" || tok == "reset" || tok == "cleanse" || tok == "purify")
            {
                SetCurseTo(player, 0f);
                return;
            }

            if (tok.StartsWith("+") || tok.StartsWith("-"))
            {
                float val;
                if (float.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                {
                    if (val < -1000f) val = -1000f;
                    if (val > 1000f) val = 1000f;
                    AdjustCurse(player, val);
                    return;
                }
            }
            else
            {
                float target;
                if (float.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out target))
                {
                    if (target < -1000f) target = -1000f;
                    if (target > 1000f) target = 1000f;
                    SetCurseTo(player, target);
                    return;
                }
            }

            AddLog("Valor invalido. Ejemplos: curse 0 | curse -2 | curse -1.5 | curse +1 | cleanse");
        }

        private void SetCurseTo(PlayerController player, float target)
        {
            if (player == null || player.stats == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }
            float current = player.stats.GetStatValue(PlayerStats.StatType.Curse);
            float delta = target - current;
            AdjustCurse(player, delta);
        }

        private void AdjustCurse(PlayerController player, float delta)
        {
            if (player == null || player.stats == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }

            float before = player.stats.GetStatValue(PlayerStats.StatType.Curse);
            player.CurrentCurseMeterValue = 0f;

            if (Math.Abs(delta) >= 0.0001f)
            {
                if (player.ownerlessStatModifiers == null)
                {
                    player.ownerlessStatModifiers = new List<StatModifier>();
                }
                if (m_curseMod != null && player.ownerlessStatModifiers.Contains(m_curseMod))
                {
                    m_curseMod.amount += delta;
                }
                else
                {
                    m_curseMod = StatModifier.Create(PlayerStats.StatType.Curse, StatModifier.ModifyMethod.ADDITIVE, delta);
                    player.ownerlessStatModifiers.Add(m_curseMod);
                }
                player.stats.RecalculateStats(player, true, false);
            }

            float after = player.stats.GetStatValue(PlayerStats.StatType.Curse);
            int totalInt = PlayerStats.GetTotalCurse();
            bool reaperRemoved = false;
            if (after < 10f && totalInt < 10)
            {
                reaperRemoved = TryDespawnLordOfTheJammed();
            }

            if (Math.Abs(delta) < 0.0001f)
            {
                AddLog(string.Format("Maldicion actual: {0} (sin cambios).", after.ToString("0.##", CultureInfo.InvariantCulture)));
            }
            else
            {
                AddLog(string.Format("Maldicion: {0} -> {1} ({2} | total equipo: {3})", before.ToString("0.##", CultureInfo.InvariantCulture), after.ToString("0.##", CultureInfo.InvariantCulture), FormatSigned(after - before), totalInt));
            }

            if (reaperRemoved)
            {
                AddLog("Lord of the Jammed eliminado.");
            }
        }

        private bool TryDespawnLordOfTheJammed()
        {
            bool removed = false;
            try
            {
                if (SuperReaperController.Instance != null && SuperReaperController.Instance.gameObject != null)
                {
                    UnityEngine.Object.Destroy(SuperReaperController.Instance.gameObject);
                    removed = true;
                }
                if (GameManager.HasInstance && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.CurseReaperActive)
                {
                    GameManager.Instance.Dungeon.CurseReaperActive = false;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex);
            }
            return removed;
        }

        private static string GetPickupLabel(PickupObject po)
        {
            if (po == null) return "N/D";
            string display = null;
            try { display = po.EncounterNameOrDisplayName; } catch { }
            if (string.IsNullOrEmpty(display))
            {
                try { display = po.DisplayName; } catch { }
            }
            if (string.IsNullOrEmpty(display) && po.gameObject != null)
            {
                display = po.gameObject.name;
            }
            if (string.IsNullOrEmpty(display))
            {
                display = "id_" + po.PickupObjectId;
            }
            return display.Trim();
        }

        private static float SumCurse(StatModifier[] mods)
        {
            if (mods == null) return 0f;
            float total = 0f;
            for (int i = 0; i < mods.Length; i++)
            {
                StatModifier m = mods[i];
                if (m != null && m.statToBoost == PlayerStats.StatType.Curse && m.modifyType == StatModifier.ModifyMethod.ADDITIVE)
                {
                    total += m.amount;
                }
            }
            return total;
        }

        private static float SumCurse(List<StatModifier> mods)
        {
            if (mods == null) return 0f;
            float total = 0f;
            for (int i = 0; i < mods.Count; i++)
            {
                StatModifier m = mods[i];
                if (m != null && m.statToBoost == PlayerStats.StatType.Curse && m.modifyType == StatModifier.ModifyMethod.ADDITIVE)
                {
                    total += m.amount;
                }
            }
            return total;
        }

        private static float GetGunCurse(Gun g, out float passiveCurse, out float heldCurse)
        {
            passiveCurse = 0f;
            heldCurse = 0f;
            if (g == null) return 0f;
            passiveCurse = SumCurse(g.passiveStatModifiers);
            heldCurse = SumCurse(g.currentGunStatModifiers);
            return passiveCurse + heldCurse;
        }

        private static float GetPassiveCurse(PassiveItem pi)
        {
            if (pi == null) return 0f;
            float total = SumCurse(pi.passiveStatModifiers);
            BasicStatPickup bsp = pi as BasicStatPickup;
            if (bsp != null)
            {
                total += SumCurse(bsp.modifiers);
            }
            return total;
        }

        private static float GetActiveCurse(PlayerItem ai)
        {
            if (ai == null) return 0f;
            return SumCurse(ai.passiveStatModifiers);
        }

        private static string FormatSigned(float v)
        {
            string s = v.ToString("0.##", CultureInfo.InvariantCulture);
            return (v > 0f) ? ("+" + s) : s;
        }

        private void ShowInventory(PlayerController player)
        {
            if (player == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }

            string hpTxt = "N/D";
            string armorTxt = "0";
            if (player.healthHaver != null)
            {
                hpTxt = string.Format("{0:0.#}/{1:0.#}", player.healthHaver.GetCurrentHealth(), player.healthHaver.GetMaxHealth());
                armorTxt = string.Format("{0:0.#}", player.healthHaver.Armor);
            }
            int keys = (player.carriedConsumables != null) ? player.carriedConsumables.KeyBullets : 0;
            int money = (player.carriedConsumables != null) ? player.carriedConsumables.Currency : 0;
            float totalCurse = (player.stats != null) ? player.stats.GetStatValue(PlayerStats.StatType.Curse) : 0f;
            int totalCurseInt = PlayerStats.GetTotalCurse();
            float invCurseSum = 0f;

            AddLog(string.Format("=== EQUIPO ACTUAL | Salud: {0} | Arm: {1} | Fogueos: {2} | Llaves: {3} | $: {4} | Maldicion: {5} ===", hpTxt, armorTxt, player.Blanks, keys, money, totalCurse.ToString("0.##", CultureInfo.InvariantCulture)));

            // Armas
            List<Gun> guns = (player.inventory != null) ? player.inventory.AllGuns : null;
            Gun currentGun = (player.inventory != null) ? player.inventory.CurrentGun : null;
            int gunCount = (guns != null) ? guns.Count : 0;
            AddLog(string.Format("ARMAS ({0}):", gunCount));
            if (guns != null && guns.Count > 0)
            {
                for (int i = 0; i < guns.Count; i++)
                {
                    Gun g = guns[i];
                    if (g == null) continue;
                    string marker = (g == currentGun) ? "*" : " ";
                    string ammoTxt = g.InfiniteAmmo ? "infinita" : string.Format("{0}/{1}", g.CurrentAmmo, g.AdjustedMaxAmmo);
                    float passiveCurse;
                    float heldCurse;
                    float gunCurse = GetGunCurse(g, out passiveCurse, out heldCurse);
                    invCurseSum += passiveCurse;
                    if (g == currentGun)
                    {
                        invCurseSum += heldCurse;
                    }
                    string curseTag = "";
                    if (Math.Abs(gunCurse) > 0.001f)
                    {
                        if (Math.Abs(heldCurse) > 0.001f && Math.Abs(passiveCurse) < 0.001f)
                        {
                            curseTag = string.Format(" [MALDICION {0} al empuñar]", FormatSigned(heldCurse));
                        }
                        else
                        {
                            curseTag = string.Format(" [MALDICION {0}]", FormatSigned(gunCurse));
                        }
                    }
                    AddLog(string.Format(" {0} [{1}] {2} ({3}) - municion: {4}{5}", marker, g.PickupObjectId, GetPickupLabel(g), FormatQuality(g.quality), ammoTxt, curseTag));
                }
            }
            else
            {
                AddLog("  (ninguna)");
            }

            // Activos
            List<PlayerItem> actives = player.activeItems;
            int activeCount = (actives != null) ? actives.Count : 0;
            AddLog(string.Format("OBJETOS ACTIVOS ({0}):", activeCount));
            if (actives != null && actives.Count > 0)
            {
                for (int i = 0; i < actives.Count; i++)
                {
                    PlayerItem ai = actives[i];
                    if (ai == null) continue;
                    float ac = GetActiveCurse(ai);
                    invCurseSum += ac;
                    string curseTag = (Math.Abs(ac) > 0.001f) ? string.Format(" [MALDICION {0}]", FormatSigned(ac)) : "";
                    AddLog(string.Format("   [{0}] {1} ({2}){3}", ai.PickupObjectId, GetPickupLabel(ai), FormatQuality(ai.quality), curseTag));
                }
            }
            else
            {
                AddLog("  (ninguno)");
            }

            // Pasivos
            List<PassiveItem> passives = player.passiveItems;
            int passiveCount = (passives != null) ? passives.Count : 0;
            AddLog(string.Format("OBJETOS PASIVOS ({0}):", passiveCount));
            if (passives != null && passives.Count > 0)
            {
                for (int i = 0; i < passives.Count; i++)
                {
                    PassiveItem pi = passives[i];
                    if (pi == null) continue;
                    float pc = GetPassiveCurse(pi);
                    invCurseSum += pc;
                    string curseTag = (Math.Abs(pc) > 0.001f) ? string.Format(" [MALDICION {0}]", FormatSigned(pc)) : "";
                    AddLog(string.Format("   [{0}] {1} ({2}){3}", pi.PickupObjectId, GetPickupLabel(pi), FormatQuality(pi.quality), curseTag));
                }
            }
            else
            {
                AddLog("  (ninguno)");
            }

            float otherCurse = totalCurse - invCurseSum;
            if (Math.Abs(otherCurse) > 0.01f)
            {
                AddLog(string.Format("OTRA MALDICION (altares/robos/especias): {0}", FormatSigned(otherCurse)));
            }
            string jammedWarn = (totalCurseInt >= 10) ? " [!] LORD OF THE JAMMED ACTIVO" : "";
            AddLog(string.Format("MALDICION TOTAL: {0} (entero: {1}){2}", totalCurse.ToString("0.##", CultureInfo.InvariantCulture), totalCurseInt, jammedWarn));
        }

        private bool IsValidRandomCandidate(CatalogEntry e, PlayerController player, List<int> pickedIds)
        {
            if (e == null) return false;
            if (pickedIds.Contains(e.Id)) return false;
            if (player != null && player.HasPickupID(e.Id)) return false;

            PickupObject po = PickupObjectDatabase.GetById(e.Id);
            if (po == null || po.gameObject == null) return false;
            if (po.encounterTrackable == null) return false;
            if (po.encounterTrackable.SuppressInInventory) return false;
            if (po.encounterTrackable.journalData != null && po.encounterTrackable.journalData.SuppressInAmmonomicon) return false;
            return true;
        }

        private List<CatalogEntry> PickRandomByQuality(PlayerController player, bool isGun, string quality, int count, List<int> pickedIds, ref int remainingActiveSlots)
        {
            List<CatalogEntry> pool = new List<CatalogEntry>();
            for (int i = 0; i < m_catalog.Count; i++)
            {
                CatalogEntry e = m_catalog[i];
                if (e.Quality != quality) continue;
                if (isGun)
                {
                    if (e.Kind != PickupKind.Gun) continue;
                }
                else
                {
                    if (e.Kind == PickupKind.Gun) continue;
                    if (e.Kind == PickupKind.Active && remainingActiveSlots <= 0) continue;
                }
                if (!IsValidRandomCandidate(e, player, pickedIds)) continue;
                pool.Add(e);
            }

            // Mezcla Fisher-Yates
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = m_rng.Next(i + 1);
                CatalogEntry tmp = pool[i];
                pool[i] = pool[j];
                pool[j] = tmp;
            }

            List<CatalogEntry> chosen = new List<CatalogEntry>();
            for (int i = 0; i < pool.Count && chosen.Count < count; i++)
            {
                CatalogEntry e = pool[i];
                if (!isGun && e.Kind == PickupKind.Active)
                {
                    if (remainingActiveSlots <= 0) continue;
                    remainingActiveSlots--;
                }
                chosen.Add(e);
                pickedIds.Add(e.Id);
            }

            // Si faltaron objetos por falta de ranuras activas, completar con pasivos
            if (!isGun && chosen.Count < count)
            {
                for (int i = 0; i < pool.Count && chosen.Count < count; i++)
                {
                    CatalogEntry e = pool[i];
                    if (e.Kind != PickupKind.Passive) continue;
                    if (pickedIds.Contains(e.Id)) continue;
                    chosen.Add(e);
                    pickedIds.Add(e.Id);
                }
            }

            return chosen;
        }

        private void GiveRandomPack(PlayerController player, bool clearFirst)
        {
            if (player == null)
            {
                AddLog("No hay jugador activo.");
                return;
            }
            EnsureCatalog();
            if (!m_catalogBuilt)
            {
                AddLog("El catalogo aun no esta listo.");
                return;
            }

            if (clearFirst)
            {
                ClearInventory(player, "all");
            }

            int currentActives = (player.activeItems != null) ? player.activeItems.Count : 0;
            int remainingActiveSlots = Math.Max(0, player.maxActiveItemsHeld - currentActives);
            List<int> pickedIds = new List<int>();

            string[] tiers = new string[] { "S", "A", "B", "C" };
            int[] counts = new int[] { 1, 2, 2, 2 };

            List<CatalogEntry> pickedGuns = new List<CatalogEntry>();
            List<CatalogEntry> pickedItems = new List<CatalogEntry>();

            for (int t = 0; t < tiers.Length; t++)
            {
                pickedGuns.AddRange(PickRandomByQuality(player, true, tiers[t], counts[t], pickedIds, ref remainingActiveSlots));
            }
            for (int t = 0; t < tiers.Length; t++)
            {
                pickedItems.AddRange(PickRandomByQuality(player, false, tiers[t], counts[t], pickedIds, ref remainingActiveSlots));
            }

            AddLog("=== PACK ALEATORIO ENTREGADO ===");
            AddLog(string.Format("ARMAS ({0}):", pickedGuns.Count));
            for (int i = 0; i < pickedGuns.Count; i++)
            {
                CatalogEntry e = pickedGuns[i];
                PickupObject po = PickupObjectDatabase.GetById(e.Id);
                if (po != null && po.gameObject != null)
                {
                    try
                    {
                        LootEngine.GivePrefabToPlayer(po.gameObject, player);
                        AddLog(string.Format("  [{0}] {1} ({2})", e.Id, e.DisplayName, e.Quality));
                    }
                    catch (Exception ex)
                    {
                        AddLog(string.Format("  ERROR [{0}] {1}: {2}", e.Id, e.DisplayName, ex.Message));
                    }
                }
            }

            AddLog(string.Format("OBJETOS ({0}):", pickedItems.Count));
            for (int i = 0; i < pickedItems.Count; i++)
            {
                CatalogEntry e = pickedItems[i];
                PickupObject po = PickupObjectDatabase.GetById(e.Id);
                if (po != null && po.gameObject != null)
                {
                    try
                    {
                        LootEngine.GivePrefabToPlayer(po.gameObject, player);
                        AddLog(string.Format("  [{0}] {1} ({2} · {3})", e.Id, e.DisplayName, e.Quality, e.KindLabel));
                    }
                    catch (Exception ex)
                    {
                        AddLog(string.Format("  ERROR [{0}] {1}: {2}", e.Id, e.DisplayName, ex.Message));
                    }
                }
            }

            AddKeys(player, 5);
            AddBlanks(player, 10);
            AddArmor(player, 3);

            if (player.ForceZeroHealthState)
            {
                AddArmor(player, 5);
                AddLog("Personaje sin corazones: +5 contenedores convertidos en +5 armadura extra.");
            }
            else
            {
                try
                {
                    StatModifier hpMod = StatModifier.Create(PlayerStats.StatType.Health, StatModifier.ModifyMethod.ADDITIVE, 5f);
                    if (player.ownerlessStatModifiers == null)
                    {
                        player.ownerlessStatModifiers = new List<StatModifier>();
                    }
                    player.ownerlessStatModifiers.Add(hpMod);
                    if (player.stats != null)
                    {
                        player.stats.RecalculateStats(player, true, false);
                    }
                    if (player.healthHaver != null)
                    {
                        player.healthHaver.FullHeal();
                    }
                    AddLog("Contenedores de vida: +5 (salud restaurada al maximo).");
                }
                catch (Exception ex)
                {
                    AddLog("Error al anadir contenedores de vida: " + ex.Message);
                    Logger.LogError(ex);
                }
            }
        }

        private void ClearInventory(PlayerController player, string mode)
        {
            if (mode != "guns" && mode != "items" && mode != "all")
            {
                AddLog("Uso: clear [guns|items|all]");
                return;
            }
            if (mode == "guns" || mode == "all")
            {
                if (player.inventory != null && player.inventory.AllGuns != null)
                {
                    List<Gun> guns = player.inventory.AllGuns;
                    int removed = 0;
                    for (int i = guns.Count - 1; i >= 1; i--)
                    {
                        Gun g = guns[i];
                        if (g != null)
                        {
                            player.inventory.DestroyGun(g);
                            removed++;
                        }
                    }
                    AddLog(string.Format("Eliminadas {0} arma(s) (se conserva la inicial).", removed));
                }
            }
            if (mode == "items" || mode == "all")
            {
                player.RemoveAllActiveItems();
                player.RemoveAllPassiveItems();
                AddLog("Objetos activos y pasivos eliminados.");
            }
        }

        private static Texture2D MakeTex(Color col)
        {
            Texture2D t = new Texture2D(1, 1);
            t.SetPixel(0, 0, col);
            t.Apply();
            return t;
        }

        private void InitStyles()
        {
            if (m_stylesReady)
            {
                return;
            }
            m_texBg = MakeTex(new Color(0.08f, 0.06f, 0.11f, 0.96f));
            m_texPanel = MakeTex(new Color(0.14f, 0.10f, 0.18f, 0.95f));
            m_texHeader = MakeTex(new Color(0.36f, 0.18f, 0.09f, 1.0f));
            m_texGold = MakeTex(new Color(0.95f, 0.76f, 0.30f, 1.0f));
            m_texRed = MakeTex(new Color(0.75f, 0.15f, 0.18f, 1.0f));
            m_texRedHover = MakeTex(new Color(0.88f, 0.22f, 0.25f, 1.0f));
            m_texBorder = MakeTex(new Color(0.24f, 0.18f, 0.28f, 1.0f));
            m_texInput = MakeTex(new Color(0.92f, 0.86f, 0.68f, 1.0f));

            m_windowStyle = new GUIStyle(GUI.skin.window);
            m_windowStyle.normal.background = m_texBg;
            m_windowStyle.onNormal.background = m_texBg;
            m_windowStyle.normal.textColor = new Color(0.95f, 0.76f, 0.30f);
            m_windowStyle.fontSize = 13;
            m_windowStyle.fontStyle = FontStyle.Bold;
            m_windowStyle.padding = new RectOffset(10, 10, 8, 10);

            m_headerStyle = new GUIStyle(GUI.skin.box);
            m_headerStyle.normal.background = m_texHeader;
            m_headerStyle.normal.textColor = new Color(0.95f, 0.76f, 0.30f);
            m_headerStyle.fontSize = 15;
            m_headerStyle.fontStyle = FontStyle.Bold;
            m_headerStyle.alignment = TextAnchor.MiddleLeft;
            m_headerStyle.padding = new RectOffset(10, 10, 6, 6);

            m_panelStyle = new GUIStyle(GUI.skin.box);
            m_panelStyle.normal.background = m_texPanel;
            m_panelStyle.padding = new RectOffset(8, 8, 6, 6);

            m_btnStyle = new GUIStyle(GUI.skin.button);
            m_btnStyle.normal.background = m_texBorder;
            m_btnStyle.hover.background = m_texHeader;
            m_btnStyle.active.background = m_texGold;
            m_btnStyle.normal.textColor = new Color(0.94f, 0.89f, 0.81f);
            m_btnStyle.hover.textColor = Color.white;
            m_btnStyle.active.textColor = Color.black;
            m_btnStyle.fontSize = 12;
            m_btnStyle.fontStyle = FontStyle.Bold;
            m_btnStyle.padding = new RectOffset(8, 8, 4, 4);

            m_btnActiveStyle = new GUIStyle(m_btnStyle);
            m_btnActiveStyle.normal.background = m_texGold;
            m_btnActiveStyle.hover.background = m_texGold;
            m_btnActiveStyle.normal.textColor = new Color(0.16f, 0.09f, 0.0f);
            m_btnActiveStyle.hover.textColor = new Color(0.16f, 0.09f, 0.0f);

            m_btnRedStyle = new GUIStyle(m_btnStyle);
            m_btnRedStyle.normal.background = m_texRed;
            m_btnRedStyle.hover.background = m_texRedHover;
            m_btnRedStyle.normal.textColor = Color.white;

            m_labelStyle = new GUIStyle(GUI.skin.label);
            m_labelStyle.normal.textColor = new Color(0.94f, 0.89f, 0.81f);
            m_labelStyle.fontSize = 12;

            m_mutedStyle = new GUIStyle(m_labelStyle);
            m_mutedStyle.normal.textColor = new Color(0.68f, 0.62f, 0.74f);
            m_mutedStyle.fontSize = 11;

            m_logStyle = new GUIStyle(m_labelStyle);
            m_logStyle.normal.textColor = new Color(0.62f, 1.0f, 0.62f);
            m_logStyle.fontSize = 12;
            m_logStyle.wordWrap = true;

            m_inputStyle = new GUIStyle(GUI.skin.textField);
            m_inputStyle.normal.background = m_texInput;
            m_inputStyle.focused.background = m_texInput;
            m_inputStyle.normal.textColor = new Color(0.22f, 0.13f, 0.07f);
            m_inputStyle.focused.textColor = new Color(0.12f, 0.07f, 0.03f);
            m_inputStyle.fontSize = 13;
            m_inputStyle.fontStyle = FontStyle.Bold;
            m_inputStyle.padding = new RectOffset(6, 6, 4, 4);

            m_stylesReady = true;
        }

        private void OnGUI()
        {
            if (!m_open)
            {
                return;
            }
            InitStyles();

            GUI.depth = -10000;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // Ajustar ventana si la pantalla es más pequeña
            float maxW = Math.Max(420f, Screen.width - 20f);
            float maxH = Math.Max(320f, Screen.height - 20f);
            if (m_windowRect.width > maxW) m_windowRect.width = maxW;
            if (m_windowRect.height > maxH) m_windowRect.height = maxH;
            if (m_windowRect.x + m_windowRect.width > Screen.width) m_windowRect.x = Math.Max(0f, Screen.width - m_windowRect.width);
            if (m_windowRect.y + m_windowRect.height > Screen.height) m_windowRect.y = Math.Max(0f, Screen.height - m_windowRect.height);

            // Manejar teclas en campo de consola antes del Layout/Window
            Event ev = Event.current;
            if (m_tab == 0 && ev != null && ev.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "GungeonConsoleInput")
            {
                if (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)
                {
                    string cmd = m_consoleInput;
                    m_consoleInput = "";
                    ExecuteCommand(cmd);
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.UpArrow && m_history.Count > 0)
                {
                    if (m_historyIndex < 0) m_historyIndex = m_history.Count - 1;
                    else if (m_historyIndex > 0) m_historyIndex--;
                    m_consoleInput = m_history[m_historyIndex];
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.DownArrow && m_history.Count > 0)
                {
                    if (m_historyIndex >= 0 && m_historyIndex < m_history.Count - 1)
                    {
                        m_historyIndex++;
                        m_consoleInput = m_history[m_historyIndex];
                    }
                    else
                    {
                        m_historyIndex = -1;
                        m_consoleInput = "";
                    }
                    ev.Use();
                }
            }

            m_windowRect = GUI.Window(WindowId, m_windowRect, DrawWindow, "", m_windowStyle);
            GUI.BringWindowToFront(WindowId);

            if (Event.current != null && m_windowRect.Contains(Event.current.mousePosition))
            {
                EventType et = Event.current.type;
                if (et == EventType.MouseDown || et == EventType.MouseUp || et == EventType.MouseDrag || et == EventType.ScrollWheel)
                {
                    FlushAllGameInputs(true);
                    Event.current.Use();
                }
            }

            if (m_drawSoftCursor && Event.current != null && Event.current.type == EventType.Repaint && m_texGold != null && m_texBg != null)
            {
                Vector2 mp = Event.current.mousePosition;
                GUI.DrawTexture(new Rect(mp.x - 7f, mp.y - 2f, 14f, 4f), m_texBg);
                GUI.DrawTexture(new Rect(mp.x - 2f, mp.y - 7f, 4f, 14f), m_texBg);
                GUI.DrawTexture(new Rect(mp.x - 6f, mp.y - 1f, 12f, 2f), m_texGold);
                GUI.DrawTexture(new Rect(mp.x - 1f, mp.y - 6f, 2f, 12f), m_texGold);
            }
        }

        private void DrawWindow(int windowId)
        {
            // Cabecera
            GUILayout.BeginHorizontal(m_headerStyle);
            GUILayout.Label("AMMONOMICON SANDBOX · Enter the Gungeon", m_headerStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(m_drawSoftCursor ? "Cursor: ON (F3)" : "Cursor (F3)", m_drawSoftCursor ? m_btnActiveStyle : m_btnStyle, GUILayout.Width(112f), GUILayout.Height(24f)))
            {
                m_drawSoftCursor = !m_drawSoftCursor;
            }
            bool newPause = GUILayout.Toggle(m_pauseWhenOpen, " Pausar al abrir", m_labelStyle, GUILayout.Width(130f));
            if (newPause != m_pauseWhenOpen)
            {
                m_pauseWhenOpen = newPause;
                if (m_pauseWhenOpen && !m_pausedByUs)
                {
                    m_savedTimeScale = Time.timeScale;
                    Time.timeScale = 0f;
                    m_pausedByUs = true;
                }
                else if (!m_pauseWhenOpen && m_pausedByUs)
                {
                    Time.timeScale = m_savedTimeScale;
                    m_pausedByUs = false;
                }
            }
            if (GUILayout.Button("X", m_btnRedStyle, GUILayout.Width(32f), GUILayout.Height(24f)))
            {
                ClosePanel();
            }
            GUILayout.EndHorizontal();

            // Pestañas
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("CONSOLA", (m_tab == 0) ? m_btnActiveStyle : m_btnStyle, GUILayout.Height(28f)))
            {
                m_tab = 0;
                m_focusConsole = true;
            }
            if (GUILayout.Button(string.Format("BUSCADOR VISUAL ({0})", m_catalog.Count), (m_tab == 1) ? m_btnActiveStyle : m_btnStyle, GUILayout.Height(28f)))
            {
                m_tab = 1;
                EnsureCatalog();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Barra de botones rápidos sandbox
            DrawQuickBar();

            GUILayout.Space(4f);

            if (m_tab == 0)
            {
                DrawConsoleTab();
            }
            else
            {
                DrawVisualTab();
            }

            GUI.DragWindow(new Rect(0f, 0f, m_windowRect.width - 300f, 38f));
        }

        private void DrawQuickBar()
        {
            PlayerController player = GetPlayer();
            GUILayout.BeginVertical(m_panelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+Municion", m_btnStyle)) { if (player != null) RefillAmmo(player); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button(m_infAmmo ? "Mun. Inf: ON" : "Mun. Inf: OFF", m_infAmmo ? m_btnActiveStyle : m_btnStyle)) { if (player != null) SetInfAmmo(player, !m_infAmmo); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button(m_godMode ? "Dios: ON" : "Dios: OFF", m_godMode ? m_btnActiveStyle : m_btnStyle)) { if (player != null) SetGodMode(player, !m_godMode); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("Curar", m_btnStyle)) { if (player != null) HealPlayer(player); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("+2 Arm.", m_btnStyle)) { if (player != null) AddArmor(player, 2); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("+10 Llaves", m_btnStyle)) { if (player != null) AddKeys(player, 10); else AddLog("No hay jugador activo."); }
            GUILayout.EndHorizontal();
            GUILayout.Space(2f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+500 $", m_btnStyle)) { if (player != null) AddMoney(player, 500); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("+5 Fogueos", m_btnStyle)) { if (player != null) AddBlanks(player, 5); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("Mapa", m_autoRevealMap ? m_btnActiveStyle : m_btnStyle)) { RevealMap(false); }
            if (GUILayout.Button("Equipo", m_btnStyle)) { m_tab = 0; if (player != null) ShowInventory(player); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("Purificar", m_btnStyle)) { m_tab = 0; if (player != null) SetCurseTo(player, 0f); else AddLog("No hay jugador activo."); }
            if (GUILayout.Button("Pack Aleat.", m_btnActiveStyle)) { m_tab = 0; if (player != null) GiveRandomPack(player, false); else AddLog("No hay jugador activo."); }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void DrawConsoleTab()
        {
            GUILayout.BeginVertical(m_panelStyle, GUILayout.ExpandHeight(true));
            m_logScroll = GUILayout.BeginScrollView(m_logScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < m_log.Count; i++)
            {
                GUILayout.Label(m_log[i], m_logStyle);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("GungeonConsoleInput");
            m_consoleInput = GUILayout.TextField(m_consoleInput, m_inputStyle, GUILayout.Height(28f), GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Ejecutar", m_btnActiveStyle, GUILayout.Width(96f), GUILayout.Height(28f)))
            {
                string cmd = m_consoleInput;
                m_consoleInput = "";
                ExecuteCommand(cmd);
                FlushAllGameInputs(true);
                if (m_open)
                {
                    EnforceGameInputLocked();
                }
                m_focusConsole = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.Label("Ejemplos: cleanse  |  curse -2  |  inv  |  pack  |  give 480  |  map  |  infammo on", m_mutedStyle);

            if (m_focusConsole)
            {
                GUI.FocusWindow(WindowId);
                GUI.FocusControl("GungeonConsoleInput");
                m_focusConsole = false;
            }
        }

        private void DrawVisualTab()
        {
            if (!m_catalogBuilt)
            {
                EnsureCatalog();
            }
            if (!m_catalogBuilt)
            {
                GUILayout.Label("Esperando a que PickupObjectDatabase se inicialice en el juego…", m_labelStyle);
                return;
            }

            // Búsqueda
            GUILayout.BeginHorizontal();
            GUILayout.Label("Buscar:", m_labelStyle, GUILayout.Width(52f));
            m_searchQuery = GUILayout.TextField(m_searchQuery, m_inputStyle, GUILayout.Height(26f), GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Limpiar", m_btnStyle, GUILayout.Width(72f), GUILayout.Height(26f)))
            {
                m_searchQuery = "";
                m_filterKind = PickupKind.All;
                m_filterQuality = "ALL";
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Filtros tipo
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Todos", (m_filterKind == PickupKind.All) ? m_btnActiveStyle : m_btnStyle)) m_filterKind = PickupKind.All;
            if (GUILayout.Button("Armas", (m_filterKind == PickupKind.Gun) ? m_btnActiveStyle : m_btnStyle)) m_filterKind = PickupKind.Gun;
            if (GUILayout.Button("Pasivos", (m_filterKind == PickupKind.Passive) ? m_btnActiveStyle : m_btnStyle)) m_filterKind = PickupKind.Passive;
            if (GUILayout.Button("Activos", (m_filterKind == PickupKind.Active) ? m_btnActiveStyle : m_btnStyle)) m_filterKind = PickupKind.Active;
            GUILayout.Space(12f);
            string[] quals = new string[] { "ALL", "S", "A", "B", "C", "D", "Otra" };
            for (int i = 0; i < quals.Length; i++)
            {
                string q = quals[i];
                string lbl = (q == "ALL") ? "Todas" : q;
                if (GUILayout.Button(lbl, (m_filterQuality == q) ? m_btnActiveStyle : m_btnStyle))
                {
                    m_filterQuality = q;
                }
            }
            GUILayout.EndHorizontal();

            string normQ = Normalize(m_searchQuery);
            string compactQ = normQ.Replace(" ", "");
            int totalMatches = 0;
            List<CatalogEntry> shown = new List<CatalogEntry>();
            for (int i = 0; i < m_catalog.Count; i++)
            {
                CatalogEntry e = m_catalog[i];
                if (m_filterKind != PickupKind.All && e.Kind != m_filterKind) continue;
                if (m_filterQuality != "ALL" && e.Quality != m_filterQuality) continue;
                if (normQ.Length > 0)
                {
                    bool hit = e.Id.ToString() == normQ
                        || e.NormDisplay.Contains(normQ)
                        || e.NormInternal.Contains(normQ)
                        || e.NormDisplay.Replace(" ", "").Contains(compactQ)
                        || e.NormInternal.Replace(" ", "").Contains(compactQ);
                    if (!hit) continue;
                }
                totalMatches++;
                if (shown.Count < MaxVisualRows)
                {
                    shown.Add(e);
                }
            }

            GUILayout.Label(string.Format("Mostrando {0} de {1} coincidencias (usa el buscador para filtrar mas).", shown.Count, totalMatches), m_mutedStyle);

            PlayerController player = GetPlayer();
            GUILayout.BeginVertical(m_panelStyle, GUILayout.ExpandHeight(true));
            m_listScroll = GUILayout.BeginScrollView(m_listScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < shown.Count; i++)
            {
                CatalogEntry e = shown[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(string.Format("[{0}]", e.Id), m_mutedStyle, GUILayout.Width(48f));
                GUILayout.Label(string.Format("[{0}]", e.Quality), m_labelStyle, GUILayout.Width(44f));
                GUILayout.Label(e.KindLabel, m_mutedStyle, GUILayout.Width(54f));
                GUILayout.Label(e.DisplayName, m_labelStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("DAR", m_btnActiveStyle, GUILayout.Width(56f), GUILayout.Height(22f)))
                {
                    GiveById(player, e.Id, e.DisplayName, 1);
                }
                if (GUILayout.Button("SOLTAR", m_btnStyle, GUILayout.Width(68f), GUILayout.Height(22f)))
                {
                    SpawnById(player, e.Id, e.DisplayName, 1);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
