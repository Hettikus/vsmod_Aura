# Aura Effect Designer

[Open Aura Designer](https://hettikus.github.io/vsmod_Aura/) in a modern browser or open [index.html](index.html) locally. This single file includes the editor, schema, examples, validator, artwork, voice samples and third-party notices. You can copy it anywhere or serve it as a static page. The offline download `aura-designer-1.0.0-rc.10.html` includes voice preview. The original RC.9 download predates it.

Choose **New** for a starting point or **Examples** to edit a sample from Aura. Use the operation name to change an operation and **Add field** for optional settings. **Import** accepts a file or pasted JSON. **Edit** opens the complete document, including nested effects and custom provider fields.

## Preview a player voice

1. Choose **Examples** → **Voice sigh** or **Voice laugh**, then open **Visuals**. To start from scratch, add **Voice response** for a vanilla phrase or **Voice sequence** for custom notes.
2. Choose a player instrument and character pitch, then press **Play**. **Loop** repeats the same take. **New take** rolls fresh randomness for responses and pitch variation. The preview starts one phrase immediately and skips game delays, interval waits, distance and audience filters.
3. Drag a note endpoint vertically to adjust pitch or volume and horizontally to adjust timing. The playhead follows the authored timeline at the layer’s speed. Use the note fields for exact values, pauses, overlaps and vibrato.

The eight player instruments work offline in browsers that decode OGG Vorbis. **Instrument** → **Choose local file…** lets you try your own OGG or WAV sample. The file stays in this tab. The selected sample, character pitch, preview volume and take stay out of exported JSON. In game, [Aura uses the recipient’s voice](../docs/VisualsandSound.md#player-voices) and a server-provided random seed.

**Voice credits** opens the [sample credits and license links](voices/NOTICE.txt) included in the standalone file. Retain the notice when distributing the Designer. The audio files have separate rights from the MIT-licensed code.

## Editing effects

Choose **Add field** and **Conditions** on a highlight layer or participant trigger to filter the other entity. Try [Wounded animals](../examples/specs/wounded-animals.json) to select animals at or below half health. The separate effect conditions panel checks the recipient. See [watched entity conditions](../docs/Reactions.md#watched-entity-conditions) for the available inputs and timing.

For [arrow breakage reduction](../docs/EffectTypes.md#arrow-breakage-reduction), start with [Arrow recovery](../examples/specs/arrow-recovery.json) for the shooter or [Reinforced arrows](../examples/specs/reinforced-arrows.json) for the ammunition. Both examples use `add`. A value of `0.05` removes five percentage points from the break chance.

Inline notes explain the selected duration, condition, stacking policy, trigger and visual layer. Search the layer picker by name, code or description. These notes stay out of exported JSON.

When you add a layer, operation or condition, the designer fills required fields and marks them with an asterisk. Fixed values appear as read-only text. Choosing face distribution, for example, adds a face selector set to `up`. For a required choice such as texture or glow, use **Add field** to add the alternative before removing the original. Replace example paths, names and anchors with ones from your mod. Opening an existing effect leaves its settings unchanged.

**Export JSON** saves one standalone effect. It contains only Aura data. The icon generator downloads a separate PNG. Put it in your mod and use its namespaced asset path in the Icon tab. The banner feather is decorative. Changes, undo history and icon source text are kept in the current page only.

A green status means the document matches the bundled draft-07 schema. Check runtime conditions, registered provider operations, asset paths and gameplay behavior with Aura. See [Validation](../docs/Validation.md).

## Development

Run `python3 designer/build.py` from the Aura root after editing the sources, schema, examples or reference tables. The builder uses the Python standard library. Commit the regenerated file with your source changes. The [Pages workflow](../.github/workflows/designer.yml) rebuilds the page on relevant pushes to main, checks that the committed version matches, and publishes only `index.html`. Edit the template, CSS and JavaScript sources, then regenerate `index.html`.

The browser validator is Ajv 8.18.0 bundled by esbuild 0.25.5 with `esbuild node_modules/ajv/dist/ajv.js --bundle --platform=browser --minify --global-name=Ajv --outfile=designer/vendor/ajv.min.js`. Dependency versions and license notices are in [vendor/licenses.txt](vendor/licenses.txt).

The optional developer test uses Node with `playwright-core` and Chromium. Run `node designer/test.cjs` with `CHROMIUM_PATH` set to the browser executable or use Playwright's default Chromium. It loads the standalone file offline, exercises the UI, checks the examples and invalid fixtures, and validates generated operation, condition and visual presets.
