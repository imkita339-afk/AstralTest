# Environment surfaces v2

Generated with the built-in `image_gen` tool for Astral. Exact prompts are stored beside each source image.

- `StarSand-v2.png`: pale mineral sand, 1254 × 1254.
- `AncientBasalt-v2.png`: restrained dusty violet-grey rock, 1254 × 1254.
- `BiomeSurfaces-v2.png`: 1774 × 887 atlas; left panel is mycelium moss, right panel is dry industrial grit.
- `GroundCover/` contains a grass tile and a shrub-litter tile for each biome. The six 1024 × 1024 albedos have stitched repeating edges and matching normal maps. [Image generation prompts](GroundCover/GroundCover.prompt.txt)

`PrototypeSetup.EnsureProgressionEnvironment` extracts the atlas into two 887 × 887 surface assets, creates periodic derivative normal maps, configures Repeat wrapping, mipmaps and anisotropic filtering, and binds new terrain materials. It retains the original generated textures. Repeated Setup preserves existing v2 material tuning and extracted artwork.

Sand highlights come from rare fixed mineral grains in `BiomeTerrain.shader`, responding to camera and light directions. No time-based twinkling is baked into these albedos. Reduced effects disables the mineral highlights.

Spatium is a separate transparent image at `Assets/Astral/Resources/Progression/Spatium.png`, generated from the user's teal rogue planet reference. Its exact prompt is stored beside it. No source image was overwritten.

Unity import, shader compilation and gameplay visual review are performed by the main implementation chat. See `Docs/environment-progress-report.json` for implementation and verification status.
