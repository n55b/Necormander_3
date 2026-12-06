using System.Collections.Generic;
using UnityEngine;

public partial class PlayerController
{
    private void AdvanceLocomotion(Vector2 input, float deltaTime)
    {
        _locomotion.Step(input, movementAccelerationTime, movementSmoothTime, movementTurnTime, deltaTime);
        MoveDirection = _locomotion.Direction;
    }

    private void StopLocomotion(bool stopVelocity = true) => ResetLocomotion(Vector2.zero, stopVelocity);

    private void ResetLocomotion(Vector2 input, bool stopVelocity = true)
    {
        _locomotion.Reset(input);
        MoveDirection = input;
        cornerStepTime = 0f; // 대시 끝·입력 차단·경직으로 걷기가 끊기면 모서리 비키기 기억도 버린다.
        if (stopVelocity && _rb != null) _rb.linearVelocity = Vector2.zero;
    }

    public void UpdateLocomotionAnimation()
    {
        if (stat != null && stat.IsDead) return;
        if (!canChangeState) return; // 공격/대시의 모션과 재생 속도는 해당 행동이 소유한다.
        bool blocked = IsInputBlocked || IsGameplayPaused || IsCCed;
        Vector2 input = blocked ? Vector2.zero : moveInput;
        bool moving = !blocked && (input.sqrMagnitude > PlayerLocomotion.InputDeadZoneSquared || _locomotion.Direction.sqrMagnitude >= PlayerLocomotion.StopThresholdSquared);
        if (visualSquash != null)
        {
            visualSquash.SetActorAmplitude(CameraSettingsSO.Instance?.playerPoseStrength ?? .36f);
            visualSquash.Locomotion(moving);
        }
        if (moving)
        {
            TransitionToState(walkState);
            float speed = stat != null ? stat.MOVESPEED * SpeedMultiplier * roomWalkScale : 5f;
            UpdateWalkAnimSpeed(_locomotion.Direction.magnitude * speed);
        }
        else
        {
            ResetWalkAnimSpeed();
            TransitionToState(idleState);
        }
        // 감속 벡터가 이전 방향을 가리켜도 새 입력 방향으로 즉시 돌아본다.
        if (input.x > 0.1f) transform.localScale = new Vector3(-1f, transform.localScale.y, transform.localScale.z);
        else if (input.x < -0.1f) transform.localScale = new Vector3(1f, transform.localScale.y, transform.localScale.z);
    }

    /// <summary>대시 종료 후 현재 누른 방향으로 걷기를 이어간다. 대시 속도/옛 평타 전진은 넘기지 않는다.</summary>
    public void ResumeLocomotionAfterDash()
    {
        StopAttackDash();
        StopLocomotion();
        if (IsInputBlocked || IsGameplayPaused || IsCCed || (stat != null && stat.IsDead)) return;
        visualSquash?.PlayLand();
        ResetLocomotion(Vector2.ClampMagnitude(moveInput, 1f));
        if (_rb != null && stat != null) _rb.linearVelocity = _locomotion.Direction * stat.MOVESPEED * SpeedMultiplier * roomWalkScale;
        UpdateLocomotionAnimation();
    }

    public enum SpeedModifierSource
    {
        [UnityEngine.InspectorName("근접 공격")] MeleeAttack,
        [UnityEngine.InspectorName("스킬")] Skill,
        [UnityEngine.InspectorName("디버프")] Debuff
    }

    private Dictionary<SpeedModifierSource, float> _speedModifiers = new Dictionary<SpeedModifierSource, float>();

    public void SetSpeedModifier(SpeedModifierSource source, float multiplier)
    {
        _speedModifiers[source] = multiplier;
        if (multiplier <= 0f) StopLocomotion();
    }

    public void RemoveSpeedModifier(SpeedModifierSource source)
    {
        if (_speedModifiers.ContainsKey(source))
        {
            _speedModifiers.Remove(source);
        }
    }

    public float SpeedMultiplier
    {
        get
        {
            float total = 1.0f;
            foreach (var mult in _speedModifiers.Values)
            {
                total *= mult;
            }
            return total;
        }
    }

    [SerializeField, Range(1f, 2f)] private float clearedRoomSprint = 1.45f;
    private float roomWalkScale = 1f, nextSprintTrail;
    public bool IsRoomSprinting => roomWalkScale > 1.01f && MoveDirection.sqrMagnitude > .01f;
    [SerializeField, Min(0)] private float hurtPushDistance = .25f;
    private Vector2 hurtDirection;
    private float hurtTime;
    private const float HurtTravelTime = .12f;

    internal bool ReactToHit(Vector2 direction)
    {
        if (_rb == null || IsDashing || IsInputBlocked) return false;
        if (_melee != null && _melee.IsAttacking) _melee.CancelPlayerAttack();
        hurtDirection = direction.normalized;
        hurtTime = HurtTravelTime;
        return true;
    }

    private const float KnockbackSpeedSquared = 200f;

    private void FixedUpdate()
    {
        // 걷기 밖의 분기(피격 밀림·공격 한 걸음·대시)에서도 흘러야 그 뒤 걷기에 남지 않는다.
        if (cornerStepTime > 0f) cornerStepTime -= Time.fixedDeltaTime;
        if (IsInputBlocked || stat == null || stat.Health == null || stat.Health.IsDead)
        {
            StopLocomotion();
            return;
        }

        if (hurtTime > 0)
        {
            float dt = Mathf.Min(hurtTime, Time.fixedDeltaTime);
            float start = hurtTime / HurtTravelTime;
            hurtTime -= dt;
            float end = hurtTime / HurtTravelTime;
            float travel = hurtPushDistance * (start * start - end * end);
            var next = SkillCombatUtil.ClampToWall(_rb.position, hurtDirection, travel, DashRadius);
            _rb.linearVelocity = (next - _rb.position) / Time.fixedDeltaTime;
            return;
        }
        if (_isDashing)
        {
            _dashElapsed += Time.fixedDeltaTime;
            bool finished = AdvanceDash(_dashStartPosition, _dashEndPosition, _dashElapsed, _dashTravelDuration, ref _dashProgress);
            _dashTimeLeft -= Time.fixedDeltaTime;
            if (finished || _dashTimeLeft <= 0f) EndDash();
            return;
        }

        // The two-charge dodge owns velocity, invulnerability and layer until it finishes.
        if (IsDashing) return;
        if (_isAttackDashing)
        {
            if (IsCCed) StopAttackDash();
            else if (IsGameplayPaused) _rb.linearVelocity = Vector2.zero;
            else AdvanceAttackDash();
            return;
        }

        // Preserve an externally applied knockback velocity.
        if (_rb == null || _rb.linearVelocity.sqrMagnitude >= KnockbackSpeedSquared) return;
        var room = MapGenerator.Instance != null ? MapGenerator.Instance.CurrentRoom : null;
        bool sprint = room != null && room.CanSprintAt(_rb.position) && !_speedModifiers.ContainsKey(SpeedModifierSource.MeleeAttack);
        roomWalkScale = sprint ? Mathf.MoveTowards(roomWalkScale, clearedRoomSprint, Time.fixedDeltaTime * 3f) : 1f;
        float speed = stat.MOVESPEED * SpeedMultiplier * roomWalkScale;
        if (IsGameplayPaused || IsCCed || speed <= 0f)
        {
            StopLocomotion();
            return;
        }

        AdvanceLocomotion(moveInput, Time.fixedDeltaTime);
        _rb.linearVelocity = SlideAroundCorner(MoveDirection * speed);
        if (IsRoomSprinting && Time.time >= nextSprintTrail)
        {
            nextSprintTrail = Time.time + .12f;
            WorldSparkField.Emit(WorldSparkField.Kind.Sprint, _rb.position, -MoveDirection, 2);
        }
    }

    private static readonly RaycastHit2D[] cornerHits = new RaycastHit2D[8];
    private static readonly ContactPoint2D[] cornerContacts = new ContactPoint2D[16];
    private const float CornerSkin = .015f; // 비비는 벽면을 앞의 장애물로 읽지 않도록 앞쪽 판정 상자를 줄이는 폭(물리 접촉 간격 정도)
    private Vector2 cornerStep;
    private float cornerStepTime;

    private const float CornerHeadOn = .85f; // 진행 방향과 면 법선이 이보다 마주 보면(약 32도 이내) 정면으로 막힌 것

    /// <summary>
    /// 걷다가 벽·사물에 비비면 그 면으로 미는 성분을 빼서 마찰 없이 면을 따라 미끄러지게 한다. 진행 방향이 모서리에 정면으로
    /// 막혔고 옆으로 cornerSlideDistance 이내만 비키면 지나갈 수 있으면 그쪽으로 미는 속도를 준다. 막힘은 앞을 쓸어 본 상자와
    /// 지금 닿은 접촉점 둘 다로 본다(접촉 간격보다 얇게 튀어나온 턱은 상자로는 안 보인다). 옆 이동과 그 뒤의 앞길은 실제 몸 크기로
    /// 쓸어 보고 속도만 바꾸므로 벽·물·사물을 뚫지 않으며, 비킨 자리가 Ground 위가 아니면 비키지 않는다.
    /// </summary>
    private Vector2 SlideAroundCorner(Vector2 velocity)
    {
        // 방금 비켜선 쪽으로 다시 밀어 넣는 입력(벽에 비비는 대각선 입력)은 모서리를 지날 동안 빼서, 같은 턱에 되걸리지 않게 한다.
        // 비킨 쪽 반대로 돌아서는 입력(정면 약 32도 이내)은 의도한 방향 전환이라 바로 놓는다.
        if (cornerStepTime > 0f)
        {
            float back = Vector2.Dot(velocity, -cornerStep);
            if (back >= velocity.magnitude * CornerHeadOn) cornerStepTime = 0f;
            else if (back > 0f) velocity += cornerStep * back;
        }
        float walk = velocity.magnitude;
        if (cornerSlideDistance <= 0f || walk < .01f || _dashBody == null) return velocity;
        Vector2 heading = velocity / walk;
        int contacts = _rb.GetContacts(cornerContacts);
        Vector2 away = Vector2.zero;
        for (int i = 0; i < contacts; i++)
        {
            if (cornerContacts[i].collider == null || cornerContacts[i].collider.isTrigger) continue;
            Vector2 normal = cornerContacts[i].normal;
            float into = Vector2.Dot(heading, normal);
            if (into >= -.05f || into <= -CornerHeadOn) continue;
            velocity -= normal * Vector2.Dot(velocity, normal);
            away += normal;
        }
        float speed = velocity.magnitude;
        if (speed < .01f) return velocity;
        Vector2 dir = velocity / speed;
        Vector2 feet = _rb.position + DashBodyOffset;
        Vector2 body = DashBodySize;
        float reach = speed * Time.fixedDeltaTime + CornerSkin * 2f;
        bool blocked = CornerCast(feet, body - Vector2.one * (CornerSkin * 2f), dir, reach, out var hit) &&
            Vector2.Dot(hit.normal, -dir) >= CornerHeadOn;
        Vector2 side = new Vector2(-dir.y, dir.x);
        int touching = -1;
        for (int i = 0; i < contacts && touching < 0; i++)
            if (cornerContacts[i].collider != null && !cornerContacts[i].collider.isTrigger &&
                Vector2.Dot(dir, cornerContacts[i].normal) <= -CornerHeadOn) touching = i;
        if (!blocked && touching >= 0 && !CornerCast(feet, body, dir, reach, out _))
        {
            // 몸 상자로 쓸면 앞이 비었는데 물리는 막고 있다: 접촉 여유(둥근 테두리) 안에 걸친 모서리다.
            // 그 모서리 반대쪽으로 접촉 여유만큼 비키며 계속 간다.
            float lateral = Vector2.Dot(cornerContacts[touching].point - feet, side);
            return velocity - side * (Mathf.Sign(lateral) * Mathf.Min(walk, .03f / Time.fixedDeltaTime));
        }
        if (!blocked && touching < 0) return velocity;
        // 막은 면을 따라 비키고, 비킨 자리에서 그 면 너머(면 법선 반대쪽)가 트였는지 본다. 대각선으로 걸어도 면 기준으로 비킨다.
        Vector2 face = blocked ? hit.normal : cornerContacts[touching].normal;
        Vector2 through = -face;
        side = new Vector2(-face.y, face.x);
        // 비비던 면에서 멀어지는 쪽, 방금 비킨 쪽, 걷는 쪽을 먼저 본다(양쪽을 번갈아 비켜 제자리에서 떨지 않게).
        int first = Vector2.Dot(away + dir * .5f + (cornerStepTime > 0f ? cornerStep : Vector2.zero), side) >= 0f ? 1 : -1;
        var map = MapGenerator.Instance;
        // 옆으로 비킬 때는 앞에서 맞닿은(접촉 여유만큼 파고든) 면을 막힘으로 읽지 않도록 그 축만 조금 줄인 몸으로 쓴다.
        Vector2 sideways = body - new Vector2(Mathf.Abs(face.x), Mathf.Abs(face.y)) * (CornerSkin * 2f);
        for (float d = .02f; d <= cornerSlideDistance + .0001f; d += .02f)
            for (int k = 0; k < 2; k++)
            {
                Vector2 step = side * (k == 0 ? first : -first);
                Vector2 shifted = feet + step * d;
                if (CornerCast(feet, sideways, step, d, out _) || CornerCast(shifted, body, through, reach, out _)) continue;
                if (map != null && !map.HasGroundSupport(shifted + through * reach, body)) continue;
                cornerStep = step;
                cornerStepTime = .15f;
                return step * Mathf.Min(walk, (d + .01f) / Time.fixedDeltaTime);
            }
        return velocity;
    }

    private bool CornerCast(Vector2 feet, Vector2 size, Vector2 dir, float distance, out RaycastHit2D hit)
    {
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(Physics2D.GetLayerCollisionMask(gameObject.layer));
        int count = Physics2D.BoxCast(feet, size, 0f, dir, filter, cornerHits, distance);
        hit = default;
        for (int i = 0; i < count; i++)
        {
            var candidate = cornerHits[i];
            if (candidate.collider.attachedRigidbody == _rb) continue;
            if (hit.collider == null || candidate.distance < hit.distance) hit = candidate;
        }
        return hit.collider != null;
    }

    private void TryStartDodge()
    {
        if (_dodgeController != null)
        {
            if (_dodgeController.TryDash(moveInput, transform.localScale.x)) visualSquash?.PlayDash();
            return;
        }

        if (_isDashing || Time.time < _lastDashTime + DashCooldown) return;
        StartDash();
        visualSquash?.PlayDash();
    }

    /// <summary>
    /// 곡선의 이번 물리 틱 이동량을 속도로 전달한다. 무적/대시 레이어 전환은 하지 않는다.
    /// </summary>
    private void AdvanceAttackDash()
    {
        // Keep the final movement through physics. The following stationary tick also
        // settles the interpolated body before the melee controller starts the swing.
        if (_attackDashTimeLeft <= 0f)
        {
            StopAttackDash();
            return;
        }
        _attackDashTimeLeft -= Time.fixedDeltaTime;
        if (_attackDashTimeLeft < .00001f) _attackDashTimeLeft = 0f;
        float progress = Mathf.Max(_attackDashProgress, SkillCombatUtil.EvaluateMotionProgress(
            attackDashMovementCurve, 1f - _attackDashTimeLeft / attackDashDuration));
        float distance = _attackDashSpeedVal * attackDashDuration * (progress - _attackDashProgress);
        _attackDashProgress = progress;
        // 가파른 그래프라도 물리 한 틱에 벽을 넘어가지 않게 같은 경로 검사를 사용한다.
        Vector2 from = _rb.position;
        Vector2 next = SkillCombatUtil.ClampToWall(from, _attackDashDir, distance, DashRadius);
        _rb.linearVelocity = (next - from) / Time.fixedDeltaTime;
    }

    internal float AttackStepDistance => attackDashSpeed * attackDashDuration;
    internal bool IsAttackStepping => _isAttackDashing;

    public bool ApplyAttackDash(Vector2 direction, float forceMultiplier = 1.0f)
    {
        if (_rb == null || IsInputBlocked || (stat != null && stat.IsDead) || IsDashing ||
            direction.sqrMagnitude <= .001f || attackDashDuration <= 0f ||
            attackDashSpeed <= 0f || forceMultiplier <= 0f) return false;

        _isAttackDashing = true;
        _attackDashDir = direction.normalized;
        _attackDashSpeedVal = attackDashSpeed * forceMultiplier;
        _attackDashTimeLeft = attackDashDuration;
        _attackDashProgress = 0f;
        return true;
    }

    internal void StopAttackDash()
    {
        if (!_isAttackDashing) return;
        _isAttackDashing = false;
        _attackDashTimeLeft = 0f;
        if (_rb != null) _rb.linearVelocity = Vector2.zero;
    }

    internal void PlayAttackSquash() => visualSquash?.PlayAttack();

    public void SetDashLayer(bool isDash)
    {
        if (isDash)
        {
            gameObject.layer = _dashLayer;
        }
        else
        {
            RestoreDashLanding();
            gameObject.layer = _originalLayer;
        }
    }

    private void StartDash()
    {
        if (_melee != null && _melee.IsAttacking) _melee.CancelPlayerAttack();

        _isDashing = true;
        _lastDashTime = Time.time;

        SetDashLayer(true);

        // 이동 입력이 있으면 그 방향으로, 없으면 현재 바라보는 방향(또는 우측)으로 대쉬
        _dashDir = moveInput.normalized;
        if (_dashDir == Vector2.zero)
        {
            _dashDir = new Vector2(-transform.localScale.x, 0).normalized; // x scale이 -1이면 오른쪽
        }

        // Unsteppable 안전 체크 및 대시 도달 범위 축소
        float originalDist = dashSpeed * dashDuration * (stat != null ? stat.DASH_DISTANCE_MULTIPLIER : 1f);
        Vector2 start = _rb.position;
        if (MapGenerator.Instance != null && MapGenerator.Instance.HasUnsteppableBetween(start, _dashDir, originalDist))
            originalDist *= 1.5f; // 기본 회피 경로도 물을 넘을 때만 연장. Wall 제한은 그대로 유지.
        Vector2 safePos = GetSafeDashPosition(start, _dashDir, originalDist);
        _dashEndPosition = safePos;
        float actualDist = Vector2.Distance(start, safePos);
        if (actualDist > 0.0001f) _dashDir = (safePos - start).normalized;
        _dashStartPosition = _rb.position;
        _dashTravelDuration = actualDist / Mathf.Max(0.01f, dashSpeed);
        _dashElapsed = _dashProgress = 0f;
        _dashTimeLeft = _dashTravelDuration + 0.1f; // 물리 충돌로 이동 불가할 때의 안전 종료

        if (stat != null && stat.Health != null)
        {
            stat.Health.Invincible = true; // 대쉬 무적 시작
        }

    }

    private void EndDash()
    {
        _isDashing = false;

        SetDashLayer(false);

        ResumeLocomotionAfterDash();

        if (stat != null && stat.Health != null)
        {
            stat.Health.Invincible = false; // 대쉬 무적 종료
        }
    }

    public Vector2 GetSafeDashPosition(Vector2 startPos, Vector2 direction, float maxDistance)
    {
        _lastSafeDashPosition = startPos;
        _dashLandingTracked = true;
        Vector2 offset = DashBodyOffset;
        return SkillCombatUtil.GetSafeBoxDestination(startPos + offset, direction, maxDistance, DashBodySize) - offset;
    }

    // bounds.center는 물리 위치, transform.position은 보간된 표시 위치일 수 있다.
    // 둘을 빼면 FixedUpdate/강제 이동 직후 발 오프셋이 흔들리므로 로컬 콜라이더 오프셋을 사용한다.
    private Vector2 DashBodyOffset => _dashBody != null ? (Vector2)transform.TransformVector(_dashBody.offset) : Vector2.zero;
    private Vector2 DashBodySize => _dashBody != null ? (Vector2)_dashBody.bounds.size : Vector2.one * .4f;

    private void TrackDashLanding(Vector2 position)
    {
        if (SkillCombatUtil.IsSafeBoxLanding(position + DashBodyOffset, DashBodySize))
            _lastSafeDashPosition = position;
    }

    private void RestoreDashLanding()
    {
        if (!_dashLandingTracked || _rb == null) return;
        _dashLandingTracked = false;
        if (SkillCombatUtil.IsSafeBoxLanding(_rb.position + DashBodyOffset, DashBodySize)) return;
        // 물 위에서 중단되면 이미 지나온 안전 지점으로 복귀한 뒤 일반 충돌을 복원한다.
        Vector2 safe = _lastSafeDashPosition;
        if (!SkillCombatUtil.IsSafeBoxLanding(safe + DashBodyOffset, DashBodySize))
        {
            // 출발점부터 물가에 붙어 있었다면 가까운 땅 안쪽으로 밀어낸다.
            bool found = false;
            for (float r = .025f; r <= 1f && !found; r += .025f)
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * Mathf.PI / 8f;
                    Vector2 candidate = safe + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
                    if (!SkillCombatUtil.IsSafeBoxLanding(candidate + DashBodyOffset, DashBodySize)) continue;
                    Vector2 checkedPoint = SkillCombatUtil.ClampBoxToWall(safe + DashBodyOffset, candidate - safe, DashBodySize);
                    if (Vector2.Distance(checkedPoint, candidate + DashBodyOffset) > .001f) continue;
                    safe = candidate; found = true; break;
                }
        }
        _rb.position = safe;
        transform.position = new Vector3(safe.x, safe.y, transform.position.z);
        _rb.linearVelocity = Vector2.zero;
    }

    private float DashRadius
    {
        get
        {
            Collider2D body = _dashBody;
            return body != null
                ? Mathf.Max(body.bounds.extents.x, body.bounds.extents.y) + 0.02f
                : 0.3f;
        }
    }

    /// <summary>두 대쉬 컨트롤러 공용. 물리 한 틱의 이동도 Wall/최종 착지점을 넘지 않게 제한한다.</summary>
    public bool AdvanceDash(Vector2 destination, float speed)
    {
        if (_rb == null) return true;
        Vector2 from = _rb.position;
        TrackDashLanding(from);
        Vector2 next = Vector2.MoveTowards(from, destination, Mathf.Max(0f, speed) * Time.fixedDeltaTime);
        Vector2 step = next - from;
        next = SkillCombatUtil.ClampBoxToWall(from + DashBodyOffset, step, DashBodySize) - DashBodyOffset;
        _rb.linearVelocity = (next - from) / Time.fixedDeltaTime;
        return (next - from).sqrMagnitude < 0.000001f;
    }

    /// <summary>곡선 대시. 평평한 구간은 정지/종료가 아니라 대기이며, 실제 벽에 막혔을 때만 조기 종료한다.</summary>
    public bool AdvanceDash(Vector2 start, Vector2 destination, float elapsed, float duration, ref float progress)
    {
        if (_rb == null) return true;
        progress = Mathf.Max(progress, SkillCombatUtil.EvaluateMotionProgress(
            dashMovementCurve, duration > 0f ? elapsed / duration : 1f));
        Vector2 from = _rb.position;
        TrackDashLanding(from);
        Vector2 next = Vector2.Lerp(start, destination, progress);
        Vector2 step = next - from;
        Vector2 allowed = SkillCombatUtil.ClampBoxToWall(from + DashBodyOffset, step, DashBodySize) - DashBodyOffset;
        _rb.linearVelocity = (allowed - from) / Time.fixedDeltaTime;
        bool blocked = step.sqrMagnitude > 0.000001f && (allowed - from).sqrMagnitude < 0.000001f;
        bool arrived = progress >= 1f && (destination - from).sqrMagnitude < 0.000001f;
        return blocked || arrived;
    }
}
