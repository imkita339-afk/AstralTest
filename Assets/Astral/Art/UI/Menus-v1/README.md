# Astral menu component kit
82 transparent PNG sprites, 30 reusable uGUI prefabs, Lora/Golos Text fonts, RU/EN strings.
Start with Prefabs/MenuCanvas.prefab under a scene with an EventSystem, or drag individual Controls/Screens into an existing Canvas.
The canvas contains ESC-RU. Other screen layouts are in Prefabs/Screens; five Settings categories are included. Gameplay events are described in BINDINGS.md. The game now uses AstralMenu to build working main/pause/settings/LAN menus from these panels and controls; Resources/UI/MenuKit.asset contains direct runtime references. Astral > UI > Connect menu artwork to game refreshes these references, also automatically before builds.
Panel layers: Body then Rim, or Full by itself. Preserve the organic panel aspect. Nine-slice borders for simple controls come from manifest.json and are set by MenuKitSpriteImporter.
Rebuild through Astral > UI > Build menu component kit. Save custom prefab edits as variants or copies elsewhere before rebuilding.
