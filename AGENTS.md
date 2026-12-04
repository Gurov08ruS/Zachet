# Unity project conventions

- Author all game UI in Unity scenes or prefabs placed in scenes, including menus, HUD, settings, dialogs, tooltips and inventory views. UI must be visible and editable in the Hierarchy and Inspector before entering Play mode.
- Runtime scripts may update content, values, selection, visibility and interaction on serialized UI references. Do not construct, instantiate or rebuild UI hierarchies at runtime, and do not overwrite authored layouts or styles on startup.
- Keep layout, fonts, sprites, navigation and persistent UnityEvent bindings serialized. Reuse the authored UI prefabs under Assets/Game/UI/Prefabs by placing them in scenes in the Editor.
- Editor-only tools may help with explicit one-time authoring or migration. They must preserve existing authored UI on ordinary setup/build runs. Do not use ExecuteAlways or automatic import hooks to regenerate UI.
- Procedural 3D scenery is separate from UI and may be generated at runtime.
- After making changes, commit them to Git.
