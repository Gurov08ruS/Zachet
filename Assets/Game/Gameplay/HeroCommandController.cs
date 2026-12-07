using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Zachet.Gameplay
{
    public enum CommandCursorMode
    {
        Normal = 0,
        AttackTarget = 1,
        AbilityTarget = 2,
        ItemTarget = 3
    }

    /// <summary>
    /// Third-person + Warcraft-style unit selection, unlocked mouse targeting, attack command,
    /// and routing of all pressed hotkeys/buttons to the currently selected controllable hero.
    /// </summary>
    public sealed class HeroCommandController : MonoBehaviour
    {
        public Camera viewCamera;
        public ThirdPersonCamera thirdPersonCamera;
        public GameplayUnit playerHero;

        public GameplayUnit SelectedUnit { get; private set; }
        public CommandCursorMode CursorMode { get; private set; } = CommandCursorMode.Normal;
        public int PendingSlotIndex { get; private set; } = -1;
        public string StatusMessage { get; private set; } = "";

        public bool IsControllableHeroSelected =>
            SelectedUnit != null && SelectedUnit.IsAlive && SelectedUnit.team == UnitTeam.Player;

        // Queued Warcraft orders on the controllable hero
        GameplayUnit attackOrderTarget;
        bool hasMoveOrder;
        bool isAttackMoveOrder;
        Vector3 moveOrderDestination;
        float statusClearTime;

        // Ground visual rings (3D world LineRenderers, not UI)
        LineRenderer selectionRing;
        LineRenderer selectionRipple;
        LineRenderer rangeRing;
        LineRenderer aimCorridorLeft;
        LineRenderer aimCorridorRight;
        LineRenderer targetCursorRing;
        Material ringMaterial;

        static readonly Key[] ItemHotkeys = { Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N };

        void Awake()
        {
            CreateWorldRings();
        }

        void OnDestroy()
        {
            if (ringMaterial) Destroy(ringMaterial);
        }

        public void BindPlayerHero(GameplayUnit hero)
        {
            playerHero = hero;
            if (playerHero && playerHero.TryGetComponent<MeatHookAbility>(out var hook))
            {
                hook.TargetCaught -= OnHookCaught;
                hook.TargetCaught += OnHookCaught;
            }
            SelectUnit(playerHero);
        }

        void OnHookCaught(GameplayUnit caught)
        {
            if (thirdPersonCamera) thirdPersonCamera.AddTrauma(0.55f);
        }

        public void SelectUnit(GameplayUnit unit)
        {
            CancelCursorTargeting();
            SelectedUnit = (unit && unit.IsAlive) ? unit : null;
        }

        public void SelectOwnHero()
        {
            if (playerHero && playerHero.IsAlive)
                SelectUnit(playerHero);
        }

        public void EnterAttackTargetMode()
        {
            if (!IsControllableHeroSelected)
            {
                ShowTransientStatus("Сначала выберите своего героя (ЛКМ или F1 / Пробел)");
                return;
            }
            CursorMode = CommandCursorMode.AttackTarget;
            PendingSlotIndex = -1;
            ShowTransientStatus("Выбор атаки: ЛКМ по врагу — атаковать, ЛКМ по земле — атака в точку, ПКМ — отмена");
        }

        public void ActivateAbilitySlot(int index)
        {
            if (!IsControllableHeroSelected)
            {
                ShowTransientStatus("Герой не выбран — способности недоступны");
                return;
            }
            if (!SelectedUnit.TryGetComponent<HeroLoadout>(out var loadout) || loadout.abilities == null ||
                index < 0 || index >= loadout.abilities.Length)
                return;

            var ability = loadout.abilities[index];
            if (ability.isPassive) return;

            if (loadout.AbilityCooldownRemaining(index) > 0.01f)
            {
                ShowTransientStatus($"{ability.title}: перезарядка ({loadout.AbilityCooldownRemaining(index):0.1} с)");
                return;
            }
            if (SelectedUnit.CurrentMana + 0.001f < ability.manaCost)
            {
                ShowTransientStatus($"{ability.title}: недостаточно маны ({Mathf.CeilToInt(ability.manaCost)})");
                return;
            }

            if (ability.targeting == SlotTargetingMode.InstantOrToggle)
            {
                CancelCursorTargeting();
                loadout.TriggerInstantOrToggleAbility(index);
                return;
            }

            CursorMode = CommandCursorMode.AbilityTarget;
            PendingSlotIndex = index;
            ShowTransientStatus($"{ability.title}: выберите направление ЛКМ (ПКМ — отмена)");
        }

        public void ActivateItemSlot(int index)
        {
            if (!IsControllableHeroSelected)
            {
                ShowTransientStatus("Герой не выбран — предметы недоступны");
                return;
            }
            if (!SelectedUnit.TryGetComponent<HeroLoadout>(out var loadout) || loadout.items == null ||
                index < 0 || index >= loadout.items.Length)
                return;

            var item = loadout.items[index];
            if (!item.hasItem || item.targeting == SlotTargetingMode.Passive) return;

            if (loadout.ItemCooldownRemaining(index) > 0.01f)
            {
                ShowTransientStatus($"{item.title}: перезарядка ({loadout.ItemCooldownRemaining(index):0.1} с)");
                return;
            }
            if (SelectedUnit.CurrentMana + 0.001f < item.manaCost)
            {
                ShowTransientStatus($"{item.title}: недостаточно маны");
                return;
            }

            if (item.targeting == SlotTargetingMode.InstantOrToggle)
            {
                CancelCursorTargeting();
                loadout.TriggerInstantItem(index);
                return;
            }

            CursorMode = CommandCursorMode.ItemTarget;
            PendingSlotIndex = index;
            ShowTransientStatus($"{item.title}: укажите точку ЛКМ (ПКМ — отмена)");
        }

        public void CancelCursorTargeting()
        {
            CursorMode = CommandCursorMode.Normal;
            PendingSlotIndex = -1;
        }

        void ShowTransientStatus(string text, float duration = 3.2f)
        {
            StatusMessage = text;
            statusClearTime = Time.unscaledTime + duration;
        }

        void Update()
        {
            if (!viewCamera) viewCamera = Camera.main;
            if (SelectedUnit && !SelectedUnit.IsAlive)
                SelectedUnit = null;
            if (StatusMessage.Length > 0 && Time.unscaledTime >= statusClearTime && CursorMode == CommandCursorMode.Normal)
                StatusMessage = "";

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool altOrbit = kb != null && kb.leftAltKey.isPressed;

            // F1 or Space quickly selects own hero (as in Warcraft 3 / Dota)
            if (kb != null && (kb.f1Key.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                SelectOwnHero();

            // Route all pressed hotkeys ONLY into the currently selected controllable hero
            if (IsControllableHeroSelected)
            {
                HandleControllableHeroInput(kb, mouse, overUi, altOrbit);
            }
            else
            {
                // Hero is NOT selected: stop direct WASD input on playerHero and only allow unit selection clicks
                if (playerHero && playerHero.TryGetComponent<HeroMotor>(out var idleMotor) && !hasMoveOrder && !attackOrderTarget)
                    idleMotor.SetMoveInput(Vector3.zero);

                if (!overUi && !altOrbit && mouse != null && mouse.leftButton.wasPressedThisFrame)
                {
                    var clicked = PickUnitAtScreen(mouse.position.ReadValue());
                    SelectUnit(clicked);
                }
            }

            ExecuteHeroOrders();
            UpdateWorldVisuals(mouse);
        }

        void HandleControllableHeroInput(Keyboard kb, Mouse mouse, bool overUi, bool altOrbit)
        {
            var hero = SelectedUnit;
            var motor = hero.GetComponent<HeroMotor>();

            // Direct 3rd-person WASD movement routed into the selected hero
            Vector2 wasd = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) wasd.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) wasd.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) wasd.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) wasd.x -= 1f;
            }

            if (wasd.sqrMagnitude > 0.001f)
            {
                ClearOrders();
                Vector3 fwd = thirdPersonCamera ? thirdPersonCamera.PlanarForward : PlanarCameraForward();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3 moveDir = (fwd * wasd.y + right * wasd.x).normalized;
                if (motor) motor.SetMoveInput(moveDir);
            }
            else if (!hasMoveOrder && !attackOrderTarget)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
            }

            // Ability, Attack & Item hotkeys routed into the selected hero
            if (kb != null)
            {
                if (kb.fKey.wasPressedThisFrame) EnterAttackTargetMode();
                if (kb.qKey.wasPressedThisFrame) ActivateAbilitySlot(0);
                if (kb.wKey.wasPressedThisFrame) ActivateAbilitySlot(1);
                for (int i = 0; i < ItemHotkeys.Length; i++)
                    if (kb[ItemHotkeys[i]].wasPressedThisFrame) ActivateItemSlot(i);
            }

            if (mouse == null || altOrbit) return;

            // Right-Click cancels active cursor targeting, or issues Warcraft smart Attack / Move orders
            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (CursorMode != CommandCursorMode.Normal)
                {
                    CancelCursorTargeting();
                    StatusMessage = "";
                    return;
                }
                if (!overUi)
                {
                    Vector2 screenPos = mouse.position.ReadValue();
                    var clickedUnit = PickUnitAtScreen(screenPos);
                    if (clickedUnit && clickedUnit != hero && clickedUnit.team != hero.team && clickedUnit.IsAlive)
                    {
                        IssueAttackUnitOrder(clickedUnit);
                    }
                    else if (TryRaycastTerrain(screenPos, out Vector3 groundPt))
                    {
                        IssueMoveOrder(groundPt, attackMove: false);
                    }
                }
                return;
            }

            // Left-Click confirms targeting mode OR selects/deselects units Warcraft-style
            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                switch (CursorMode)
                {
                    case CommandCursorMode.AttackTarget:
                    {
                        var enemy = PickUnitAtScreen(screenPos);
                        if (enemy && enemy != hero && enemy.team != hero.team && enemy.IsAlive)
                        {
                            IssueAttackUnitOrder(enemy);
                            CancelCursorTargeting();
                            StatusMessage = "";
                        }
                        else if (TryRaycastTerrain(screenPos, out Vector3 pt))
                        {
                            IssueMoveOrder(pt, attackMove: true);
                            CancelCursorTargeting();
                            StatusMessage = "";
                        }
                        break;
                    }

                    case CommandCursorMode.AbilityTarget:
                    {
                        if (TryRaycastTerrain(screenPos, out Vector3 pt) &&
                            hero.TryGetComponent<HeroLoadout>(out var loadout))
                        {
                            ClearOrders();
                            if (loadout.CastPointAbility(PendingSlotIndex, pt))
                            {
                                CancelCursorTargeting();
                                StatusMessage = "";
                            }
                        }
                        break;
                    }

                    case CommandCursorMode.ItemTarget:
                    {
                        if (TryRaycastTerrain(screenPos, out Vector3 pt) &&
                            hero.TryGetComponent<HeroLoadout>(out var loadout))
                        {
                            ClearOrders();
                            if (loadout.CastPointItem(PendingSlotIndex, pt))
                            {
                                CancelCursorTargeting();
                                StatusMessage = "";
                            }
                        }
                        break;
                    }

                    case CommandCursorMode.Normal:
                    default:
                    {
                        var picked = PickUnitAtScreen(screenPos);
                        SelectUnit(picked);
                        break;
                    }
                }
            }
        }

        void IssueAttackUnitOrder(GameplayUnit target)
        {
            attackOrderTarget = target;
            hasMoveOrder = false;
            isAttackMoveOrder = false;
        }

        void IssueMoveOrder(Vector3 destination, bool attackMove)
        {
            attackOrderTarget = null;
            hasMoveOrder = true;
            isAttackMoveOrder = attackMove;
            moveOrderDestination = destination;
        }

        void ClearOrders()
        {
            attackOrderTarget = null;
            hasMoveOrder = false;
            isAttackMoveOrder = false;
        }

        void ExecuteHeroOrders()
        {
            if (!playerHero || !playerHero.IsControllable) return;
            var motor = playerHero.GetComponent<HeroMotor>();
            if (!motor || !motor.CanMove) return;

            if (attackOrderTarget)
            {
                if (!attackOrderTarget.IsAlive)
                {
                    attackOrderTarget = null;
                    motor.SetMoveInput(Vector3.zero);
                    return;
                }

                Vector3 diff = attackOrderTarget.transform.position - playerHero.transform.position;
                diff.y = 0f;
                float stopReach = playerHero.attackRange + playerHero.collisionRadius + attackOrderTarget.collisionRadius - 0.1f;
                if (diff.magnitude <= stopReach)
                {
                    motor.SetMoveInput(Vector3.zero);
                    playerHero.TryBasicAttack(attackOrderTarget);
                }
                else
                {
                    motor.SetMoveInput(diff.normalized);
                }
                return;
            }

            if (hasMoveOrder)
            {
                if (isAttackMoveOrder)
                {
                    var nearestEnemy = FindNearestEnemy(playerHero.transform.position, 8.5f);
                    if (nearestEnemy)
                    {
                        Vector3 toEnemy = nearestEnemy.transform.position - playerHero.transform.position;
                        toEnemy.y = 0f;
                        float reach = playerHero.attackRange + playerHero.collisionRadius + nearestEnemy.collisionRadius - 0.1f;
                        if (toEnemy.magnitude <= reach)
                        {
                            motor.SetMoveInput(Vector3.zero);
                            playerHero.TryBasicAttack(nearestEnemy);
                        }
                        else
                        {
                            motor.SetMoveInput(toEnemy.normalized);
                        }
                        return;
                    }
                }

                Vector3 toDest = moveOrderDestination - playerHero.transform.position;
                toDest.y = 0f;
                if (toDest.magnitude <= 0.45f)
                {
                    hasMoveOrder = false;
                    isAttackMoveOrder = false;
                    motor.SetMoveInput(Vector3.zero);
                }
                else
                {
                    motor.SetMoveInput(toDest.normalized);
                }
            }
        }

        GameplayUnit FindNearestEnemy(Vector3 origin, float maxRadius)
        {
            GameplayUnit best = null;
            float bestDist = maxRadius;
            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || !u.IsAlive || !playerHero || u.team == playerHero.team) continue;
                float d = Vector3.Distance(new Vector3(origin.x, 0f, origin.z), new Vector3(u.transform.position.x, 0f, u.transform.position.z));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = u;
                }
            }
            return best;
        }

        GameplayUnit PickUnitAtScreen(Vector2 screenPos)
        {
            if (!viewCamera) return null;
            Ray ray = viewCamera.ScreenPointToRay(screenPos);
            GameplayUnit best = null;
            float bestRayDist = float.MaxValue;

            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || !u.IsAlive) continue;
                Vector3 center = u.transform.position + Vector3.up * 1.0f;
                float pickRadius = Mathf.Max(0.95f, u.collisionRadius * 1.45f);
                Vector3 toCenter = center - ray.origin;
                float proj = Vector3.Dot(toCenter, ray.direction);
                if (proj < 0f) continue;
                Vector3 closest = ray.origin + ray.direction * proj;
                float perpSq = (closest - center).sqrMagnitude;
                if (perpSq <= pickRadius * pickRadius && proj < bestRayDist)
                {
                    bestRayDist = proj;
                    best = u;
                }
            }
            return best;
        }

        public bool TryRaycastTerrain(Vector2 screenPos, out Vector3 worldPoint)
        {
            worldPoint = default;
            if (!viewCamera) return false;
            Ray ray = viewCamera.ScreenPointToRay(screenPos);
            var stage = GameplayStageLandscape.Instance;
            if (!stage)
            {
                Plane flat = new Plane(Vector3.up, Vector3.zero);
                if (!flat.Raycast(ray, out float enter)) return false;
                worldPoint = ray.GetPoint(enter);
                return true;
            }

            // March along the ray to find exact intersection with procedural heightfield Height(x, z)
            const float maxDist = 180f;
            const float coarseStep = 1.5f;
            float prevT = 0.5f;
            Vector3 prevP = ray.GetPoint(prevT);
            float prevDiff = prevP.y - stage.Height(prevP.x, prevP.z);

            for (float t = prevT + coarseStep; t <= maxDist; t += coarseStep)
            {
                Vector3 p = ray.GetPoint(t);
                float diff = p.y - stage.Height(p.x, p.z);
                if (diff <= 0f && prevDiff >= 0f)
                {
                    float lo = prevT, hi = t;
                    for (int iter = 0; iter < 6; iter++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        Vector3 mp = ray.GetPoint(mid);
                        if (mp.y - stage.Height(mp.x, mp.z) > 0f) lo = mid;
                        else hi = mid;
                    }
                    worldPoint = ray.GetPoint((lo + hi) * 0.5f);
                    worldPoint.y = stage.Height(worldPoint.x, worldPoint.z);
                    return true;
                }
                prevT = t;
                prevDiff = diff;
            }
            return false;
        }

        Vector3 PlanarCameraForward()
        {
            if (!viewCamera) return Vector3.forward;
            Vector3 f = viewCamera.transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
        }

        void CreateWorldRings()
        {
            var sh = Resources.Load<Shader>("Effects/SelectionRing");
            if (!sh) sh = Shader.Find("Sprites/Default");
            ringMaterial = new Material(sh);

            selectionRing = BuildGroundLoop("SelectionRing", 64, 0.09f);
            selectionRipple = BuildGroundLoop("SelectionRipple", 64, 0.055f);
            rangeRing = BuildGroundLoop("CastRangeRing", 84, 0.07f);
            targetCursorRing = BuildGroundLoop("TargetCursorRing", 36, 0.075f);
            aimCorridorLeft = BuildGroundSegment("HookAimLeft", 0.07f);
            aimCorridorRight = BuildGroundSegment("HookAimRight", 0.07f);
        }

        LineRenderer BuildGroundLoop(string objName, int count, float width)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = ringMaterial;
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = count;
            lr.widthMultiplier = width;
            lr.alignment = LineAlignment.TransformZ;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            return lr;
        }

        LineRenderer BuildGroundSegment(string objName, float width)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = ringMaterial;
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.positionCount = 16;
            lr.widthMultiplier = width;
            lr.alignment = LineAlignment.TransformZ;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            return lr;
        }

        void UpdateWorldVisuals(Mouse mouse)
        {
            // 1. Selection Ring under SelectedUnit
            if (SelectedUnit && SelectedUnit.IsAlive)
            {
                Color col = SelectedUnit.team == UnitTeam.Player
                    ? new Color(0.28f, 0.96f, 0.38f, 0.72f)
                    : new Color(0.98f, 0.22f, 0.16f, 0.72f);
                float baseR = SelectedUnit.collisionRadius * 1.55f;
                float breath = 1f + Mathf.Sin(Time.time * 4f) * 0.045f;
                DrawTerrainCircle(selectionRing, SelectedUnit.transform.position, baseR * breath, col);

                float phase = Mathf.Repeat(Time.time * 0.8f, 1f);
                Color rippleCol = col;
                rippleCol.a *= (1f - phase) * (1f - phase) * 0.75f;
                DrawTerrainCircle(selectionRipple, SelectedUnit.transform.position, baseR * (1f + phase * 0.8f), rippleCol);
            }
            else
            {
                if (selectionRing) selectionRing.enabled = false;
                if (selectionRipple) selectionRipple.enabled = false;
            }

            // 2. Targeting Range, Hook Aim Corridor & Warcraft Attack Reticle
            rangeRing.enabled = false;
            targetCursorRing.enabled = false;
            aimCorridorLeft.enabled = false;
            aimCorridorRight.enabled = false;

            if (!IsControllableHeroSelected || CursorMode == CommandCursorMode.Normal || mouse == null)
                return;

            bool hasCursorPt = TryRaycastTerrain(mouse.position.ReadValue(), out Vector3 cursorPt);

            if (CursorMode == CommandCursorMode.AttackTarget)
            {
                Color atkCol = new Color(1f, 0.30f, 0.20f, 0.75f);
                DrawTerrainCircle(rangeRing, SelectedUnit.transform.position, SelectedUnit.attackRange + SelectedUnit.collisionRadius, atkCol);
                if (hasCursorPt)
                    DrawTerrainCircle(targetCursorRing, cursorPt, 0.85f, atkCol);
            }
            else if (CursorMode == CommandCursorMode.AbilityTarget &&
                     SelectedUnit.TryGetComponent<HeroLoadout>(out var loadout) &&
                     PendingSlotIndex >= 0 && PendingSlotIndex < loadout.abilities.Length)
            {
                var ab = loadout.abilities[PendingSlotIndex];
                Color abCol = new Color(0.42f, 0.96f, 0.48f, 0.75f);
                DrawTerrainCircle(rangeRing, SelectedUnit.transform.position, ab.castRange, abCol);
                if (hasCursorPt && PendingSlotIndex == 0 && SelectedUnit.TryGetComponent<MeatHookAbility>(out var hook))
                {
                    Vector3 dir = hook.AimDirection(cursorPt);
                    Vector3 perp = Vector3.Cross(Vector3.up, dir) * hook.hitRadius;
                    DrawTerrainSegment(aimCorridorLeft, SelectedUnit.transform.position - perp, SelectedUnit.transform.position - perp + dir * hook.range, abCol);
                    DrawTerrainSegment(aimCorridorRight, SelectedUnit.transform.position + perp, SelectedUnit.transform.position + perp + dir * hook.range, abCol);
                    DrawTerrainCircle(targetCursorRing, cursorPt, hook.hitRadius, abCol);
                }
            }
            else if (CursorMode == CommandCursorMode.ItemTarget &&
                     SelectedUnit.TryGetComponent<HeroLoadout>(out var itemLoadout) &&
                     PendingSlotIndex >= 0 && PendingSlotIndex < itemLoadout.items.Length)
            {
                var it = itemLoadout.items[PendingSlotIndex];
                Color itCol = new Color(0.95f, 0.78f, 0.34f, 0.78f);
                DrawTerrainCircle(rangeRing, SelectedUnit.transform.position, it.castRange, itCol);
                if (hasCursorPt)
                    DrawTerrainCircle(targetCursorRing, cursorPt, 1.8f, itCol);
            }
        }

        static void DrawTerrainCircle(LineRenderer lr, Vector3 center, float radius, Color color)
        {
            if (!lr) return;
            lr.startColor = lr.endColor = color;
            int n = lr.positionCount;
            var stage = GameplayStageLandscape.Instance;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                float wx = center.x + Mathf.Cos(a) * radius;
                float wz = center.z + Mathf.Sin(a) * radius;
                float wy = stage ? stage.Height(wx, wz) + 0.08f : center.y + 0.08f;
                lr.SetPosition(i, new Vector3(wx, wy, wz));
            }
            lr.enabled = true;
        }

        static void DrawTerrainSegment(LineRenderer lr, Vector3 start, Vector3 end, Color color)
        {
            if (!lr) return;
            lr.startColor = lr.endColor = color;
            int n = lr.positionCount;
            var stage = GameplayStageLandscape.Instance;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                p.y = stage ? stage.Height(p.x, p.z) + 0.14f : p.y + 0.14f;
                lr.SetPosition(i, p);
            }
            lr.enabled = true;
        }
    }
}
