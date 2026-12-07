using System;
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
        public bool InputBlockedByModal { get; set; }
        public int HoveredAbilitySlot { get; set; } = -1;
        public int HoveredItemSlot { get; set; } = -1;

        public bool IsControllableHeroSelected =>
            SelectedUnit != null && SelectedUnit.IsAlive && SelectedUnit.team == UnitTeam.Player;

        // Queued Warcraft orders on the controllable hero
        GameplayUnit attackOrderTarget;
        WorldLootDrop lootOrderTarget;
        CorpseLootContainer corpseLootOrderTarget;
        bool hasMoveOrder;
        bool isAttackMoveOrder;
        Vector3 moveOrderDestination;
        float statusClearTime;

        public event Action<CorpseLootContainer> CorpseLootReached;

        // Ground visual rings & skill range indicators (3D world Meshes + LineRenderers, not UI)
        LineRenderer selectionRing;
        LineRenderer selectionRipple;
        LineRenderer rangeRing;
        LineRenderer rangeRingInner;
        LineRenderer rangeRingOuter;
        MeshFilter rangeFillFilter;
        MeshRenderer rangeFillRenderer;
        Mesh rangeFillMesh;
        LineRenderer aimCorridorLeft;
        LineRenderer aimCorridorRight;
        LineRenderer aimPathLine;
        LineRenderer aimArrowHead;
        MeshFilter aimCorridorFillFilter;
        MeshRenderer aimCorridorFillRenderer;
        Mesh aimCorridorFillMesh;
        LineRenderer targetCursorRing;
        LineRenderer targetEnemyRing;
        Material ringMaterial;
        Material fillMaterial;

        const int RangeSegments = 96;
        const int CorridorSegments = 36;

        void Awake()
        {
            CreateWorldRings();
        }

        void OnEnable()
        {
            GameplayUnit.AnyBasicAttackImpact += OnAnyBasicAttackImpact;
        }

        void OnDisable()
        {
            GameplayUnit.AnyBasicAttackImpact -= OnAnyBasicAttackImpact;
        }

        void OnAnyBasicAttackImpact(GameplayUnit attacker, GameplayUnit target, float dealt)
        {
            if (attacker == playerHero && dealt > 0.001f && thirdPersonCamera)
                thirdPersonCamera.AddTrauma(0.14f);
        }

        void OnDestroy()
        {
            if (ringMaterial) Destroy(ringMaterial);
            if (fillMaterial) Destroy(fillMaterial);
            if (rangeFillMesh) Destroy(rangeFillMesh);
            if (aimCorridorFillMesh) Destroy(aimCorridorFillMesh);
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

            if (InputBlockedByModal)
            {
                if (playerHero && playerHero.TryGetComponent<HeroMotor>(out var modalMotor))
                    modalMotor.SetMoveInput(Vector3.zero);
                UpdateWorldVisuals(mouse);
                return;
            }

            // F1 quickly selects own hero; Space jumps
            if (kb != null)
            {
                if (kb.f1Key.wasPressedThisFrame)
                    SelectOwnHero();
                if (kb.spaceKey.wasPressedThisFrame && IsControllableHeroSelected)
                    SelectedUnit.GetComponent<HeroMotor>()?.TryJump();
            }

            // Route all pressed hotkeys ONLY into the currently selected controllable hero
            if (IsControllableHeroSelected)
            {
                HandleControllableHeroInput(kb, mouse, overUi, altOrbit);
            }
            else
            {
                // Hero is NOT selected: stop direct WASD input on playerHero and only allow unit selection clicks
                if (playerHero && playerHero.TryGetComponent<HeroMotor>(out var idleMotor) && !hasMoveOrder && !attackOrderTarget && !lootOrderTarget)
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
                hero.CancelBasicAttack();
                Vector3 fwd = thirdPersonCamera ? thirdPersonCamera.PlanarForward : PlanarCameraForward();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3 moveDir = (fwd * wasd.y + right * wasd.x).normalized;
                if (motor) motor.SetMoveInput(moveDir);
            }
            else if (!hasMoveOrder && !attackOrderTarget && !lootOrderTarget)
            {
                if (motor) motor.SetMoveInput(Vector3.zero);
            }

            // Ability, Attack, Item & Taunt hotkeys guaranteed never to overlap movement keys
            if (kb != null)
            {
                if (kb[GameplayKeybinds.AttackKey].wasPressedThisFrame) EnterAttackTargetMode();
                for (int i = 0; i < GameplayKeybinds.AbilityKeys.Length; i++)
                {
                    Key abKey = GameplayKeybinds.GetAbilityKey(i);
                    if (abKey != Key.None && kb[abKey].wasPressedThisFrame)
                        ActivateAbilitySlot(i);
                }
                for (int i = 0; i < GameplayKeybinds.ItemKeys.Length; i++)
                {
                    Key itKey = GameplayKeybinds.GetItemKey(i);
                    if (itKey != Key.None && kb[itKey].wasPressedThisFrame)
                        ActivateItemSlot(i);
                }
                if (kb[GameplayKeybinds.TauntKey].wasPressedThisFrame)
                    hero.GetComponent<HeroAnimation>()?.PlayAction(HeroAnimation.Taunt, 1.35f, 0.08f, canCancelByMove: true);
            }

            if (mouse == null || altOrbit) return;

            // Right-Click cancels active cursor targeting on press, or issues Warcraft smart order on click release (not after RMB camera orbit drag!)
            if (mouse.rightButton.wasPressedThisFrame && CursorMode != CommandCursorMode.Normal)
            {
                CancelCursorTargeting();
                StatusMessage = "";
                return;
            }

            if (mouse.rightButton.wasReleasedThisFrame)
            {
                if (thirdPersonCamera && thirdPersonCamera.WasRightDragRelease)
                    return;
                if (CursorMode != CommandCursorMode.Normal)
                    return;
                if (!overUi)
                {
                    Vector2 screenPos = mouse.position.ReadValue();
                    var clickedUnit = PickUnitAtScreen(screenPos);
                    if (clickedUnit && clickedUnit != hero && clickedUnit.team != hero.team && clickedUnit.IsAlive)
                    {
                        IssueAttackUnitOrder(clickedUnit);
                    }
                    else
                    {
                        var clickedCorpse = CorpseLootContainer.PickAtScreen(viewCamera, screenPos);
                        if (clickedCorpse && !clickedCorpse.IsEmpty)
                        {
                            IssueCorpseLootOrder(clickedCorpse);
                        }
                        else
                        {
                            var clickedLoot = WorldLootDrop.PickAtScreen(viewCamera, screenPos);
                            if (clickedLoot)
                            {
                                IssueLootOrder(clickedLoot);
                            }
                            else if (TryRaycastTerrain(screenPos, out Vector3 groundPt))
                            {
                                IssueMoveOrder(groundPt, attackMove: false);
                            }
                        }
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
                        if (picked)
                        {
                            SelectUnit(picked);
                        }
                        else
                        {
                            var clickedCorpse = CorpseLootContainer.PickAtScreen(viewCamera, screenPos);
                            if (clickedCorpse && !clickedCorpse.IsEmpty)
                                IssueCorpseLootOrder(clickedCorpse);
                            else
                                SelectUnit(null);
                        }
                        break;
                    }
                }
            }
        }

        void IssueAttackUnitOrder(GameplayUnit target)
        {
            attackOrderTarget = target;
            lootOrderTarget = null;
            corpseLootOrderTarget = null;
            hasMoveOrder = false;
            isAttackMoveOrder = false;
        }

        void IssueLootOrder(WorldLootDrop drop)
        {
            attackOrderTarget = null;
            lootOrderTarget = drop;
            corpseLootOrderTarget = null;
            hasMoveOrder = false;
            isAttackMoveOrder = false;
        }

        void IssueCorpseLootOrder(CorpseLootContainer corpse)
        {
            attackOrderTarget = null;
            lootOrderTarget = null;
            corpseLootOrderTarget = corpse;
            hasMoveOrder = false;
            isAttackMoveOrder = false;
        }

        void IssueMoveOrder(Vector3 destination, bool attackMove)
        {
            attackOrderTarget = null;
            lootOrderTarget = null;
            corpseLootOrderTarget = null;
            hasMoveOrder = true;
            isAttackMoveOrder = attackMove;
            moveOrderDestination = destination;
        }

        void ClearOrders()
        {
            attackOrderTarget = null;
            lootOrderTarget = null;
            corpseLootOrderTarget = null;
            hasMoveOrder = false;
            isAttackMoveOrder = false;
        }

        void ExecuteHeroOrders()
        {
            if (!playerHero || !playerHero.IsControllable) return;
            var motor = playerHero.GetComponent<HeroMotor>();
            if (!motor || !motor.CanMove) return;

            if (corpseLootOrderTarget)
            {
                if (corpseLootOrderTarget.IsEmpty)
                {
                    corpseLootOrderTarget = null;
                    motor.SetMoveInput(Vector3.zero);
                    return;
                }
                Vector3 toCorpse = corpseLootOrderTarget.transform.position - playerHero.transform.position;
                toCorpse.y = 0f;
                if (toCorpse.magnitude <= corpseLootOrderTarget.interactRadius)
                {
                    var reached = corpseLootOrderTarget;
                    corpseLootOrderTarget = null;
                    motor.SetMoveInput(Vector3.zero);
                    CorpseLootReached?.Invoke(reached);
                }
                else
                {
                    motor.SetMoveInput(toCorpse.normalized);
                }
                return;
            }

            if (lootOrderTarget)
            {
                Vector3 toLoot = lootOrderTarget.transform.position - playerHero.transform.position;
                toLoot.y = 0f;
                if (toLoot.magnitude <= lootOrderTarget.pickupRadius)
                {
                    lootOrderTarget.CollectBy(playerHero);
                    lootOrderTarget = null;
                    motor.SetMoveInput(Vector3.zero);
                }
                else
                {
                    motor.SetMoveInput(toLoot.normalized);
                }
                return;
            }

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
            fillMaterial = new Material(sh);

            selectionRing = BuildGroundLoop("SelectionRing", 64, 0.09f);
            selectionRipple = BuildGroundLoop("SelectionRipple", 64, 0.055f);
            rangeRing = BuildGroundLoop("CastRangeRing", RangeSegments, 0.22f);
            rangeRingInner = BuildGroundLoop("CastRangeRingInner", RangeSegments, 0.09f);
            rangeRingOuter = BuildGroundLoop("CastRangeRingOuter", RangeSegments, 0.42f);
            targetCursorRing = BuildGroundLoop("TargetCursorRing", 44, 0.12f);
            targetEnemyRing = BuildGroundLoop("TargetEnemyRing", 44, 0.14f);
            aimCorridorLeft = BuildGroundSegment("HookAimLeft", CorridorSegments, 0.12f);
            aimCorridorRight = BuildGroundSegment("HookAimRight", CorridorSegments, 0.12f);
            aimPathLine = BuildGroundSegment("AimPathLine", CorridorSegments, 0.11f);
            aimArrowHead = BuildGroundSegment("AimArrowHead", 3, 0.13f);

            rangeFillMesh = new Mesh { name = "RangeFillMesh" };
            var fillObj = new GameObject("CastRangeFill");
            fillObj.transform.SetParent(transform, false);
            rangeFillFilter = fillObj.AddComponent<MeshFilter>();
            rangeFillFilter.sharedMesh = rangeFillMesh;
            rangeFillRenderer = fillObj.AddComponent<MeshRenderer>();
            rangeFillRenderer.sharedMaterial = fillMaterial;
            rangeFillRenderer.shadowCastingMode = ShadowCastingMode.Off;
            rangeFillRenderer.receiveShadows = false;
            rangeFillRenderer.enabled = false;

            aimCorridorFillMesh = new Mesh { name = "AimCorridorFillMesh" };
            var corrObj = new GameObject("AimCorridorFill");
            corrObj.transform.SetParent(transform, false);
            aimCorridorFillFilter = corrObj.AddComponent<MeshFilter>();
            aimCorridorFillFilter.sharedMesh = aimCorridorFillMesh;
            aimCorridorFillRenderer = corrObj.AddComponent<MeshRenderer>();
            aimCorridorFillRenderer.sharedMaterial = fillMaterial;
            aimCorridorFillRenderer.shadowCastingMode = ShadowCastingMode.Off;
            aimCorridorFillRenderer.receiveShadows = false;
            aimCorridorFillRenderer.enabled = false;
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

        LineRenderer BuildGroundSegment(string objName, int count, float width)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = ringMaterial;
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.positionCount = count;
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
                DrawTerrainCircle(selectionRing, SelectedUnit.transform.position, baseR * breath, col, 0.08f);

                float phase = Mathf.Repeat(Time.time * 0.8f, 1f);
                Color rippleCol = col;
                rippleCol.a *= (1f - phase) * (1f - phase) * 0.75f;
                DrawTerrainCircle(selectionRipple, SelectedUnit.transform.position, baseR * (1f + phase * 0.8f), rippleCol, 0.08f);
            }
            else
            {
                if (selectionRing) selectionRing.enabled = false;
                if (selectionRipple) selectionRipple.enabled = false;
            }

            // 2. Targeting Range, Hook Aim Corridor, Clamped Point Preview & Hover Preview
            rangeRing.enabled = false;
            rangeRingInner.enabled = false;
            rangeRingOuter.enabled = false;
            targetCursorRing.enabled = false;
            targetEnemyRing.enabled = false;
            aimCorridorLeft.enabled = false;
            aimCorridorRight.enabled = false;
            aimPathLine.enabled = false;
            aimArrowHead.enabled = false;
            if (rangeFillRenderer) rangeFillRenderer.enabled = false;
            if (aimCorridorFillRenderer) aimCorridorFillRenderer.enabled = false;

            if (!IsControllableHeroSelected) return;

            // Hover range preview over HUD slots when cursor is not already in a targeting mode
            if (CursorMode == CommandCursorMode.Normal)
            {
                if (HoveredAbilitySlot >= 0 && SelectedUnit.TryGetComponent<HeroLoadout>(out var hLoadout) &&
                    hLoadout.abilities != null && HoveredAbilitySlot < hLoadout.abilities.Length)
                {
                    var ab = hLoadout.abilities[HoveredAbilitySlot];
                    if (ab != null && ab.castRange > 0.1f)
                    {
                        Color col = new Color(0.40f, 0.92f, 0.62f, 0.78f);
                        DrawRangeIndicator(SelectedUnit.transform.position, ab.castRange, col);
                    }
                }
                else if (HoveredItemSlot >= 0 && SelectedUnit.TryGetComponent<HeroLoadout>(out var hiLoadout) &&
                         hiLoadout.items != null && HoveredItemSlot < hiLoadout.items.Length)
                {
                    var it = hiLoadout.items[HoveredItemSlot];
                    if (it != null && it.hasItem && it.castRange > 0.1f)
                    {
                        Color col = new Color(0.95f, 0.78f, 0.34f, 0.78f);
                        DrawRangeIndicator(SelectedUnit.transform.position, it.castRange, col);
                    }
                }
                return;
            }

            if (mouse == null) return;
            bool hasCursorPt = TryRaycastTerrain(mouse.position.ReadValue(), out Vector3 cursorPt);

            if (CursorMode == CommandCursorMode.AttackTarget)
            {
                Color atkCol = new Color(1f, 0.32f, 0.22f, 0.85f);
                DrawRangeIndicator(SelectedUnit.transform.position, SelectedUnit.attackRange + SelectedUnit.collisionRadius, atkCol);
                if (hasCursorPt)
                    DrawTerrainCircle(targetCursorRing, cursorPt, 0.85f, atkCol, 0.18f);
            }
            else if (CursorMode == CommandCursorMode.AbilityTarget &&
                     SelectedUnit.TryGetComponent<HeroLoadout>(out var loadout) &&
                     PendingSlotIndex >= 0 && PendingSlotIndex < loadout.abilities.Length)
            {
                var ab = loadout.abilities[PendingSlotIndex];
                Color abCol = new Color(0.36f, 0.96f, 0.48f, 0.85f);
                DrawRangeIndicator(SelectedUnit.transform.position, ab.castRange, abCol);

                if (hasCursorPt && PendingSlotIndex == 0 && SelectedUnit.TryGetComponent<MeatHookAbility>(out var hook))
                {
                    Vector3 origin = SelectedUnit.transform.position;
                    Vector3 dir = hook.AimDirection(cursorPt);
                    Vector3 perp = Vector3.Cross(Vector3.up, dir) * hook.hitRadius;
                    Vector3 endPos = origin + dir * hook.range;

                    var firstHit = FindFirstUnitInLine(SelectedUnit, origin, dir, hook.range, hook.hitRadius, out float hitDist);
                    bool willHitEnemy = firstHit != null && firstHit.team != SelectedUnit.team;
                    Color corrCol = willHitEnemy
                        ? new Color(1f, 0.48f, 0.22f, 0.92f)
                        : new Color(0.45f, 0.98f, 0.56f, 0.85f);

                    float effectiveLen = firstHit ? Mathf.Clamp(hitDist, 0.6f, hook.range) : hook.range;
                    Vector3 corrEnd = origin + dir * effectiveLen;

                    DrawTerrainSegment(aimCorridorLeft, origin - perp, corrEnd - perp, corrCol, 0.22f);
                    DrawTerrainSegment(aimCorridorRight, origin + perp, corrEnd + perp, corrCol, 0.22f);
                    DrawTerrainSegment(aimPathLine, origin, corrEnd, new Color(corrCol.r, corrCol.g, corrCol.b, 0.42f), 0.09f);
                    DrawTerrainCorridorFill(origin, dir, effectiveLen, hook.hitRadius, new Color(corrCol.r, corrCol.g, corrCol.b, 0.22f));
                    DrawTerrainArrowHead(corrEnd, dir, hook.hitRadius * 1.25f, corrCol);

                    Vector3 clampedCursor = ClampPlanarDistance(origin, cursorPt, hook.range);
                    DrawTerrainCircle(targetCursorRing, clampedCursor, hook.hitRadius, corrCol, 0.22f);

                    if (firstHit)
                    {
                        float lockPulse = 1f + Mathf.Sin(Time.time * 8f) * 0.12f;
                        Color hitCol = firstHit.team != SelectedUnit.team
                            ? new Color(1f, 0.30f, 0.22f, 0.96f)
                            : new Color(0.95f, 0.85f, 0.32f, 0.96f);
                        DrawTerrainCircle(targetEnemyRing, firstHit.transform.position, firstHit.collisionRadius * 1.48f * lockPulse, hitCol, 0.25f);
                    }
                }
            }
            else if (CursorMode == CommandCursorMode.ItemTarget &&
                     SelectedUnit.TryGetComponent<HeroLoadout>(out var itemLoadout) &&
                     PendingSlotIndex >= 0 && PendingSlotIndex < itemLoadout.items.Length)
            {
                var it = itemLoadout.items[PendingSlotIndex];
                Color itCol = new Color(0.96f, 0.80f, 0.34f, 0.85f);
                DrawRangeIndicator(SelectedUnit.transform.position, it.castRange, itCol);
                if (hasCursorPt)
                {
                    Vector3 origin = SelectedUnit.transform.position;
                    Vector3 flat = cursorPt - origin;
                    flat.y = 0f;
                    bool outOfRange = flat.magnitude > it.castRange;
                    Vector3 landing = ClampPlanarDistance(origin, cursorPt, it.castRange);
                    Color markerCol = outOfRange ? new Color(1f, 0.50f, 0.22f, 0.92f) : itCol;

                    DrawTerrainSegment(aimPathLine, origin, landing, markerCol, 0.18f);
                    DrawTerrainCircle(targetCursorRing, landing, 4.5f, markerCol, 0.20f);
                    DrawTerrainCircle(targetEnemyRing, landing, 0.75f, Color.white, 0.22f);
                }
            }
        }

        void DrawRangeIndicator(Vector3 center, float radius, Color color)
        {
            if (radius <= 0.05f) return;
            float pulse = 1f + Mathf.Sin(Time.time * 3.5f) * 0.06f;
            DrawTerrainCircle(rangeRing, center, radius, color, 0.22f);
            Color innerCol = new Color(color.r, color.g, color.b, color.a * 0.42f);
            DrawTerrainCircle(rangeRingInner, center, radius * 0.92f, innerCol, 0.10f);
            Color outerCol = new Color(color.r, color.g, color.b, color.a * 0.30f * pulse);
            DrawTerrainCircle(rangeRingOuter, center, radius + 0.18f, outerCol, 0.42f);
            DrawTerrainRangeFill(center, radius, new Color(color.r, color.g, color.b, 0.28f * pulse));
        }

        void DrawTerrainRangeFill(Vector3 center, float radius, Color fillColor)
        {
            if (!rangeFillMesh || !rangeFillRenderer) return;
            const int segs = 48;
            var verts = new Vector3[segs * 2 + 1];
            var cols = new Color[segs * 2 + 1];
            var tris = new int[segs * 9];

            var stage = GameplayStageLandscape.Instance;
            float cy = stage ? stage.Height(center.x, center.z) + 0.11f : center.y + 0.11f;
            verts[0] = new Vector3(center.x, cy, center.z);
            cols[0] = new Color(fillColor.r, fillColor.g, fillColor.b, 0.03f);

            float innerR = radius * 0.72f;
            Color midCol = new Color(fillColor.r, fillColor.g, fillColor.b, fillColor.a * 0.28f);

            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                float cos = Mathf.Cos(a);
                float sin = Mathf.Sin(a);

                float ix = center.x + cos * innerR;
                float iz = center.z + sin * innerR;
                float iy = stage ? stage.Height(ix, iz) + 0.11f : center.y + 0.11f;
                verts[1 + i] = new Vector3(ix, iy, iz);
                cols[1 + i] = midCol;

                float wx = center.x + cos * radius;
                float wz = center.z + sin * radius;
                float wy = stage ? stage.Height(wx, wz) + 0.11f : center.y + 0.11f;
                verts[1 + segs + i] = new Vector3(wx, wy, wz);
                cols[1 + segs + i] = fillColor;

                int next = (i + 1) % segs;
                int b = i * 9;
                tris[b] = 0; tris[b + 1] = 1 + next; tris[b + 2] = 1 + i;
                tris[b + 3] = 1 + i; tris[b + 4] = 1 + next; tris[b + 5] = 1 + segs + next;
                tris[b + 6] = 1 + i; tris[b + 7] = 1 + segs + next; tris[b + 8] = 1 + segs + i;
            }

            rangeFillMesh.Clear();
            rangeFillMesh.vertices = verts;
            rangeFillMesh.colors = cols;
            rangeFillMesh.triangles = tris;
            rangeFillMesh.RecalculateBounds();
            rangeFillRenderer.enabled = true;
        }

        void DrawTerrainCorridorFill(Vector3 origin, Vector3 dir, float length, float halfWidth, Color fillColor)
        {
            if (!aimCorridorFillMesh || !aimCorridorFillRenderer) return;
            const int steps = 16;
            var verts = new Vector3[(steps + 1) * 2];
            var cols = new Color[(steps + 1) * 2];
            var tris = new int[steps * 6];
            Vector3 perp = Vector3.Cross(Vector3.up, dir).normalized * halfWidth;
            var stage = GameplayStageLandscape.Instance;

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector3 c = origin + dir * (length * t);
                Vector3 l = c - perp;
                Vector3 r = c + perp;
                l.y = stage ? stage.Height(l.x, l.z) + 0.13f : origin.y + 0.13f;
                r.y = stage ? stage.Height(r.x, r.z) + 0.13f : origin.y + 0.13f;
                verts[i * 2] = l;
                verts[i * 2 + 1] = r;
                cols[i * 2] = fillColor;
                cols[i * 2 + 1] = fillColor;

                if (i < steps)
                {
                    int b = i * 2;
                    int ti = i * 6;
                    tris[ti] = b;
                    tris[ti + 1] = b + 2;
                    tris[ti + 2] = b + 1;
                    tris[ti + 3] = b + 1;
                    tris[ti + 4] = b + 2;
                    tris[ti + 5] = b + 3;
                }
            }

            aimCorridorFillMesh.Clear();
            aimCorridorFillMesh.vertices = verts;
            aimCorridorFillMesh.colors = cols;
            aimCorridorFillMesh.triangles = tris;
            aimCorridorFillMesh.RecalculateBounds();
            aimCorridorFillRenderer.enabled = true;
        }

        void DrawTerrainArrowHead(Vector3 tipCenter, Vector3 dir, float size, Color color)
        {
            if (!aimArrowHead) return;
            Vector3 perp = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 tip = tipCenter + dir * (size * 0.45f);
            Vector3 leftWing = tipCenter - dir * (size * 0.55f) - perp * size;
            Vector3 rightWing = tipCenter - dir * (size * 0.55f) + perp * size;

            var stage = GameplayStageLandscape.Instance;
            leftWing.y = stage ? stage.Height(leftWing.x, leftWing.z) + 0.21f : tipCenter.y + 0.21f;
            tip.y = stage ? stage.Height(tip.x, tip.z) + 0.21f : tipCenter.y + 0.21f;
            rightWing.y = stage ? stage.Height(rightWing.x, rightWing.z) + 0.21f : tipCenter.y + 0.21f;

            aimArrowHead.startColor = aimArrowHead.endColor = color;
            aimArrowHead.SetPosition(0, leftWing);
            aimArrowHead.SetPosition(1, tip);
            aimArrowHead.SetPosition(2, rightWing);
            aimArrowHead.enabled = true;
        }

        static Vector3 ClampPlanarDistance(Vector3 origin, Vector3 target, float maxRange)
        {
            Vector3 flat = target - origin;
            flat.y = 0f;
            if (flat.magnitude > maxRange && maxRange > 0.01f)
                flat = flat.normalized * maxRange;
            Vector3 result = origin + flat;
            if (GameplayStageLandscape.Instance)
                result.y = GameplayStageLandscape.Instance.Height(result.x, result.z);
            return result;
        }

        static GameplayUnit FindFirstUnitInLine(GameplayUnit caster, Vector3 origin, Vector3 dir, float range, float hitRadius, out float bestAlong)
        {
            GameplayUnit best = null;
            bestAlong = range;
            var all = GameplayUnit.All;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (!u || u == caster || !u.IsAlive || u.IsHooked) continue;
                Vector3 rel = u.transform.position - origin;
                rel.y = 0f;
                float along = Vector3.Dot(rel, dir);
                if (along < 0.2f || along > range) continue;
                float r = hitRadius + u.collisionRadius;
                float perpSq = (rel - dir * along).sqrMagnitude;
                if (perpSq <= r * r && along < bestAlong)
                {
                    bestAlong = along;
                    best = u;
                }
            }
            return best;
        }

        static void DrawTerrainCircle(LineRenderer lr, Vector3 center, float radius, Color color, float heightOffset = 0.08f)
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
                float wy = stage ? stage.Height(wx, wz) + heightOffset : center.y + heightOffset;
                lr.SetPosition(i, new Vector3(wx, wy, wz));
            }
            lr.enabled = true;
        }

        static void DrawTerrainSegment(LineRenderer lr, Vector3 start, Vector3 end, Color color, float heightOffset = 0.14f)
        {
            if (!lr) return;
            lr.startColor = lr.endColor = color;
            int n = lr.positionCount;
            var stage = GameplayStageLandscape.Instance;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                p.y = stage ? stage.Height(p.x, p.z) + heightOffset : p.y + heightOffset;
                lr.SetPosition(i, p);
            }
            lr.enabled = true;
        }
    }
}
