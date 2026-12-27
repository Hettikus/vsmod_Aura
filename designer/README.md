# Aura Effect Designer

[Open Aura Designer](https://hettikus.github.io/vsmod_Aura/) in a modern browser. For the RC.8 version, [download the standalone HTML](https://github.com/Hettikus/vsmod_Aura/releases/download/1.0.0-rc.8/aura-designer-1.0.0-rc.8.html) and open the saved file. If you have the source tree, open [index.html](index.html) locally. This single file includes the editor, schema, examples, validator, artwork and third-party notices. You can copy it anywhere or serve it as a static page.

Choose **New** for a starting point or **Examples** to edit a sample from Aura. Use the operation name to change an operation and **Add field** for optional settings. **Import** accepts a file or pasted JSON. **Edit** opens the complete document, including nested effects and custom provider fields.

Inline notes explain the selected duration, condition, stacking policy, trigger and visual layer. Search the layer picker by name, code or description. These notes stay out of exported JSON.

When you add a layer, operation or condition, the designer fills required fields and marks them with an asterisk. Fixed values appear as read-only text. Choosing face distribution, for example, adds a face selector set to `up`. For a required choice such as texture or glow, use **Add field** to add the alternative before removing the original. Replace example paths, names and anchors with ones from your mod. Opening an existing effect leaves its settings unchanged.

**Export JSON** saves one standalone effect. It contains only Aura data. The icon generator downloads a separate PNG. Put it in your mod and use its namespaced asset path in the Icon tab. The banner feather is decorative. Changes, undo history and icon source text are kept in the current page only.

A green status means the document matches the bundled draft-07 schema. Check runtime conditions, registered provider operations, asset paths and gameplay behavior with Aura. See [Validation](../docs/Validation.md).

## Development

Run `python3 designer/build.py` from the Aura root after editing the sources, schema, examples or reference tables. The builder uses the Python standard library. Commit the regenerated file with your source changes. The [Pages workflow](../.github/workflows/designer.yml) rebuilds the page on relevant pushes to main, checks that the committed version matches, and publishes only `index.html`. Edit the template, CSS and JavaScript sources, then regenerate `index.html`.

The browser validator is Ajv 8.18.0 bundled by esbuild 0.25.5 with `esbuild node_modules/ajv/dist/ajv.js --bundle --platform=browser --minify --global-name=Ajv --outfile=designer/vendor/ajv.min.js`. Dependency versions and license notices are in [vendor/licenses.txt](vendor/licenses.txt).

The optional developer test uses Node with `playwright-core` and Chromium. Run `node designer/test.cjs` with `CHROMIUM_PATH` set to the browser executable or use Playwright's default Chromium. It loads the standalone file offline, exercises the UI, checks the examples and invalid fixtures, and validates generated operation, condition and visual presets.
