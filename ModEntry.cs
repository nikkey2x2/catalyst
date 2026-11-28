using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using System.Linq;
using TMPro;

namespace Catalyst
{
    public class ModEntry : IMod
    {
        public static ModEntry Instance { get; private set; }
        public ModManifest Manifest { get; private set; }
        internal static class Log
        {
            private static ModLog _logger;

            public static void Init(ModManifest manifest)
            {
                try
                {
                    _logger = new ModLog(manifest);
                }
                catch { }
            }

            public static void Info(string message)
            {
                try { _logger?.Log(message); } catch { }
            }

            public static void Warn(string message)
            {
                try { _logger?.Warning(message); } catch { }
            }

            public static void Error(string message)
            {
                try { _logger?.Error(message); } catch { }
            }
        }


        public void Init(ModManifest manifest)
        {
            Instance = this;
            Manifest = manifest;
            string modId = (manifest != null) ? manifest.ID : "nikkey2x2.catalyst";
            Log.Init(manifest);
            ModKeyBindings.Register();
            ModSettings.Initialize(modId);
        }

        public void OnEnable()
        {
            try
            {
                ModHook.OnGameLoadedLate += OnGameLoadedLate;
                ModHook.OnDifficultyApplied += OnDifficultyApplied;
                if (PlayerStore.Instance != null)
                {
                    ModInputManager.Ensure();
                }
            }
            catch (Exception ex)
            {
                Log.Error("OnEnable failed: " + ex.Message);
            }
        }

        public void OnDisable()
        {
            try
            {
                ModHook.OnGameLoadedLate -= OnGameLoadedLate;
                ModHook.OnDifficultyApplied -= OnDifficultyApplied;
                ModInputManager.Dispose();
            }
            catch (Exception ex)
            {
                Log.Error("OnDisable failed: " + ex.Message);
            }
        }

        private void OnGameLoadedLate()
        {
            ModInputManager.Ensure();
        }

        private void OnDifficultyApplied(string difficultyId)
        {
            ModInputManager.Ensure();
        }

        internal static class ModKeyBindings
        {
            public const string AccelerateId = "catalyst_accelerate_main";
            public static KeyCode Accelerate => KeyBindHelper.Get(AccelerateId);
            private static readonly KeyDef[] AllBindings = new KeyDef[]
            {
                new KeyDef(AccelerateId, KeyCode.A, "hk_catalyst_main", "hk_catalyst_main_desc"),
            };

            private static bool _registered;

            public static IEnumerable<string> GetAllIds()
            {
                for (int i = 0; i < AllBindings.Length; i++)
                {
                    yield return AllBindings[i].Id;
                }
            }

            public static void Register()
            {
                if (_registered) return;
                _registered = true;

                try
                {
                    foreach (var def in AllBindings)
                    {
                        EnsureBinding(def.Id, def.DefaultKey, def.Label);
                    }
                    ReloadSavedBindings();
                    GameOptionRegistry.EnsureVanilla();
                    foreach (var def in AllBindings)
                    {
                        EnsureOption(def.Id, def.Label, def.Tooltip);
                    }
                    ModInputHandler.RefreshKeys();
                }
                catch (Exception ex)
                {
                    Log.Warn("Keybindings registration failed: " + ex.Message);
                }
            }

            private static void EnsureBinding(string id, KeyCode defaultKey, string labelText)
            {
                if (KeyBindHelper.Find(id) == null)
                {
                    KeyBindHelper.Bindings.Add(new KeyBindHelper.Binding
                    {
                        id = id,
                        defaultKey = defaultKey,
                        label = () => Text.Get(labelText)
                    });
                }
            }

            private static void EnsureOption(string id, string labelText, string tipText)
            {
                if (GameOptionRegistry.FindSection("keybind") == null)
                    return;

                string optionId = GameOptionRegistry.KeyBindOptionId(id);
                GameOptionRegistry.Entry existing = GameOptionRegistry.Find(optionId);

                if (existing != null)
                {
                    existing.tooltip = () => Text.Get(tipText);
                    existing.setKey = delegate (KeyCode value) { SetBinding(id, value); };
                    return;
                }

                GameOptionRegistry.Add("keybind", GameOptionRegistry.KeyBind(
                    optionId,
                    () => labelText,
                    () => KeyBindHelper.Get(id),
                    delegate (KeyCode value) { SetBinding(id, value); },
                    () => Text.Get(tipText)
                ));
            }

            private static void SetBinding(string id, KeyCode value)
            {
                KeyBindHelper.Set(id, value);
                ModInputHandler.RefreshKeys();
            }

            private static void ReloadSavedBindings()
            {
                try
                {
                    FieldInfo fieldInfo = AccessTools.Field(typeof(KeyBindHelper), "loaded");
                    if (fieldInfo != null && AllBindings.Length > 0)
                    {
                        fieldInfo.SetValue(null, false);
                        KeyBindHelper.Get(AllBindings[0].Id);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("Keybind reload failed: " + ex.Message);
                }
            }

            private struct KeyDef
            {
                public readonly string Id;
                public readonly KeyCode DefaultKey;
                public readonly string Label;
                public readonly string Tooltip;

                public KeyDef(string id, KeyCode defaultKey, string label, string tooltip)
                {
                    Id = id;
                    DefaultKey = defaultKey;
                    Label = label;
                    Tooltip = tooltip;
                }
            }
        }

        internal static class ModInputManager
        {
            private static GameObject _handlerObject;

            public static void Ensure()
            {
                try
                {
                    if (_handlerObject == null)
                    {
                        if (InputActionManager.current == null)
                        {
                            return;
                        }

                        _handlerObject = new GameObject("Catalyst_InputHandler");
                        _handlerObject.AddComponent<ModInputHandler>();
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("Input handler creation failed: " + ex.Message);
                }
            }

            public static void Dispose()
            {
                try
                {
                    if (_handlerObject != null)
                    {
                        UnityEngine.Object.Destroy(_handlerObject);
                    }
                }
                catch { }
                _handlerObject = null;
            }
        }

        public class ModInputHandler : InputActionHandler
        {
            private static readonly List<KeyCode> Keys = new List<KeyCode>();

            public override List<KeyCode> keyListeners => Keys;

            public static void RefreshKeys()
            {
                try
                {
                    Keys.Clear();
                    foreach (string id in ModKeyBindings.GetAllIds())
                    {
                        KeyCode key = KeyBindHelper.Get(id);
                        if (key != KeyCode.None && !Keys.Contains(key))
                        {
                            Keys.Add(key);
                        }
                    }
                }
                catch { }
            }

            private void Awake()
            {
                base.priority = 10000;
                RefreshKeys();
            }

            protected override bool OnEventInit() => true;

            protected override void OnEventPress(ISet<KeyCode> keysPressed)
            {
                try
                {
                    if (keysPressed == null || keysPressed.Count == 0) return;
                    if (KeyBindHelper.SuppressHotkeys) return;
                    if (StoreUIManager.Instance != null && StoreUIManager.IsAnyTyping()) return;

                    if (keysPressed.Contains(ModKeyBindings.Accelerate))
                    {
                        OnAccelerate();
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("Key press execution failed: " + ex.Message);
                }
            }


            private void OnAccelerate()
            {
                if (!KeyBindHelper.GetKeyDown(ModKeyBindings.AccelerateId) || PlayerStore.Instance == null)
                {
                    return;
                }
                StoreUIManager instance = StoreUIManager.Instance;
                if (instance == null || (ItemMouseDragHandler.current != null && ItemMouseDragHandler.current.IsDraggingItem))
                {
                    return;
                }
                if (!instance.hoveringStoreUI)
                {
                    GameItem gameItem = RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
                    if (gameItem != null && gameItem.onOneSecondItemFunc != null && !WaterHelper.IsEmpty(gameItem))
                    {
                        int[] current = WaterHelper.GetLiquidParts(gameItem);
                        int repeatCount = 1;
                        int i;
                        for (i = 0; i < ModSettings.MaxSteps; i++)
                        {
                            if (gameItem is GameItemElement element && element.IsDestroyed() || WaterHelper.IsEmpty(gameItem))
                            {
                                break;
                            }
                            double currentTemp = gameItem.GetTagReadonly("CONTAINER_TEMP_TAG").GetDouble();
                            gameItem.onOneSecondItemFunc(gameItem, gameItem.parentInventory, null);
                            gameItem.ModifyTag("CONTAINER_TEMP_TAG", delegate (TagState state)
                            {
                                state.Enable().SetDouble(currentTemp);
                            }, skipValidate: true);
                            int[] next = WaterHelper.GetLiquidParts(gameItem);
                            if (current.SequenceEqual(next))
                            {
                                repeatCount++;
                                if (repeatCount >= ModSettings.StableSteps)
                                {
                                    break;
                                }
                            }
                            else
                            {
                                repeatCount = 1;
                                current = next;
                            }
                        }
                        int skippedSteps = i - repeatCount + 2;
                        if (i == ModSettings.MaxSteps)
                        {
                            Log.Info($"Maximum of {ModSettings.MaxSteps} skipped steps reached");
                            SpawnIndicator(gameItem, "▶▶", Color.red, 5f);
                        } else if (skippedSteps > 0)
                        {
                            Log.Info($"Skipped {skippedSteps} steps");
                            SpawnIndicator(gameItem, "▶▶", Color.green, 5f);
                        } else
                        {
                            SpawnIndicator(gameItem, "?", Color.yellow);
                        }
                    }
                }
            }

            protected override void OnEventRelease(ISet<KeyCode> keysReleased) { }
            protected override void OnEventMouseMove(Vector3 mousePosition, Vector3 mouseDelta) { }
            protected override void OnEventMouseScroll(Vector2 scrollDelta) { }
            protected override bool OnEventUpdate() => false;
            protected override void OnEventReset() { }
        }

        internal static class Text
        {
            private static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>
            {
                { "hk_catalyst_main", "Accelerate reaction" },
                { "hk_catalyst_main_desc", "Hovering over a chemical container and pressing the key will rapidly tick the reactions inside, usually until stable.\nSource: Catalyst" },
                { "opt_max_steps", "Maximum steps" },
                { "opt_max_steps_desc", "Maximum amount of steps to simulate (range 25-1000); prevents looping if the reaction doesn't become stable for some reason. Set to high number to immediately finish the reaction, or lower it to 25 to skip less steps and reduce lag. Default: 500." },
                { "opt_stable_steps","Stable steps" },
                { "opt_stable_steps_desc","How many steps in a row must be identical for the reaction to be considered done (range 2-20); keeping this at 3 should cover the vast majority of reactions. Default: 3." }
            };

            public static string Get(string key, params object[] args)
            {
                if (string.IsNullOrEmpty(key))
                {
                    return "";
                }
                string value = null;
                try
                {
                    value = ModHelper.GetLocalized("nikkey2x2.catalyst", key, args);
                }
                catch
                {
                }
                if (string.IsNullOrEmpty(value) || value == key)
                {
                    if (!Defaults.TryGetValue(key, out value))
                    {
                        return key;
                    }
                    try
                    {
                        return (args != null && args.Length != 0) ? string.Format(value, args) : value;
                    }
                    catch
                    {
                        return value;
                    }
                }
                return value;
            }
        }
        internal static class ModSettings
        {
            private static ConfigEntry<int> _maxSteps;
            public static float MaxSteps => _maxSteps != null ? _maxSteps.Value : 500;

            private static ConfigEntry<int> _stableSteps;
            public static float StableSteps => _stableSteps != null ? _stableSteps.Value : 3;

            public static void Initialize(string modId)
            {
                try
                {
                    ModConfig config = ModHelper.GetConfig(modId);

                    _maxSteps = config.Define(
                        "max_steps",
                        500,
                        "",
                        () => Text.Get("opt_max_steps"),
                        min: 25,
                        max: 1000,
                        tooltip: () => Text.Get("opt_max_steps_desc")
                    );

                    _stableSteps = config.Define(
                        "stable_steps",
                        3,
                        "",
                        () => Text.Get("opt_stable_steps"),
                        min: 2,
                        max: 20,
                        tooltip: () => Text.Get("opt_stable_steps_desc")
                    );
                }
                catch (Exception ex)
                {
                    Log.Warn("Mod settings init failed: " + ex.Message);
                }
            }
        }

        private static void SpawnIndicator(GameItem item, string symbol, Color color, float size=8f)
        {
            if (RenderHandler.current == null || RenderHandler.current.overlayRoot == null)
            {
                return;
            }

            // Attempt to get the center of the item; fallback to the mouse position if unavailable
            Vector2 pos = Input.mousePosition;
            if (item is GameItemElement element && element.rectTransform != null)
            {
                RectTransform rt = element.rectTransform;
                // Convert the local center of the rectangle into world/screen coordinates
                pos = rt.TransformPoint(rt.rect.center);
            }

            // Use a unique key for ModHelper so your coroutines can be managed safely
            ModHelper.StartCoroutine("nikkey2x2.catalyst", AnimateIndicator(pos, symbol, color, size));
        }

        private static IEnumerator AnimateIndicator(Vector2 position, string symbol, Color color, float size)
        {
            TreeNodeRender node = TreeNodeRender.InstantiateText();
            if (node == null)
            {
                yield break;
            }

            try
            {
                node.SetParent(RenderHandler.current.overlayRoot);
                if (node.text == null)
                {
                    yield break;
                }

                // Configure TextMeshPro properties
                node.text.text = symbol;
                node.text.fontSize = size; // Adjust this to make the icon larger or smaller
                node.text.enableAutoSizing = false;
                node.text.alignment = TextAlignmentOptions.Center;
                node.text.fontStyle = FontStyles.Bold;
                node.text.color = color;
                node.text.outlineWidth = 0.2f;
                node.text.outlineColor = Color.black;
                node.text.raycastTarget = false; // Crucial so it doesn't block mouse clicks!
                node.text.enabled = true;

                // Center the pivot and set the bounding box
                node.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                node.rectTransform.sizeDelta = new Vector2(100f, 100f);
                node.rectTransform.position = new Vector3(position.x, position.y, node.rectTransform.position.z);

                // Respect the game's UI scaling
                float scale = 1f;
                if (RenderHandler.current.windowUICanvas != null && RenderHandler.current.windowUICanvas.scaleFactor > 0f)
                {
                    scale = RenderHandler.current.windowUICanvas.scaleFactor;
                }
                node.rectTransform.localScale = new Vector3(scale, scale, 1f);

                // Wait and fade out over 1 second
                float duration = 1.0f;
                float elapsed = 0f;

                while (elapsed < duration)
                {
                    yield return null;
                    elapsed += Time.unscaledDeltaTime;

                    if (node != null && node.text != null)
                    {
                        Color c = color;
                        // Keep full opacity for the first 0.3s, then linearly fade to 0 over the remaining 0.7s
                        c.a = elapsed < 0.3f ? 1f : Mathf.Clamp01(1f - (elapsed - 0.3f) / 0.7f);
                        node.text.color = c;
                    }
                }
            }
            finally
            {
                // Always clean up the GameObject, even if the coroutine is stopped early
                if (node != null && node.gameObject != null)
                {
                    UnityEngine.Object.Destroy(node.gameObject);
                }
            }
        }

    }
}