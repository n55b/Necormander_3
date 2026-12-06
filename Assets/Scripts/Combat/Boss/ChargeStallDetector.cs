using UnityEngine;

/// <summary>
/// 돌진이 "실제로 전진하고 있는가"를 본다. 돌진의 진짜 종료 조건은 '벽 레이어(Wall/Object)에 캐스트가 닿았다'가 아니라
/// '더 못 나아간다'이다. 앞을 내다보는 캐스트는 정해진 레이어만 보므로, 그 밖의 무언가(맵 경계 콜라이더, 구덩이 타일 등)에
/// 물리적으로 막히면 아무것도 못 잡고 돌진이 최대 시간 끝까지 벽에 갈린다.
/// 일반 차저(ChargerAIPatternSO)와 엘리트 차저(EliteChargerAIPatternSO)의 두 돌진이 함께 쓴다 — 예전엔 두 사본이 따로 있었다.
///
/// 첫 이동이 관측되기 전에는 판정하지 않는다 — rb.linearVelocity 는 Update 에서 넣고 실제 이동은 FixedUpdate 에서
/// 일어나서, 시작 직후 몇 프레임은 정상적으로도 위치가 그대로다.
/// </summary>
internal struct ChargeStallDetector
{
    /// <summary>이만큼(초) 계속 못 나아가면 막힌 것으로 본다. 물리 스텝 몇 번을 버티는 값.</summary>
    internal const float StallGrace = 0.06f;
    /// <summary>기대 이동량의 이 비율도 못 가면 '안 움직인 것'. 벽에 비스듬히 스치는 경우까지 잡으려고 넉넉히 둔다.</summary>
    internal const float MinAdvanceRatio = 0.25f;

    private Vector2 _lastPos;
    private bool _hasMoved;
    private float _stalledTime;

    public ChargeStallDetector(Vector2 startPos)
    {
        _lastPos = startPos;
        _hasMoved = false;
        _stalledTime = 0f;
    }

    /// <param name="chargeSpeed">월드 단위/초. 기대 이동량 = chargeSpeed × deltaTime.</param>
    public bool IsStalled(Vector2 currentPos, float chargeSpeed, float deltaTime)
    {
        // 돌진 중인 몬스터마다 매 프레임 도는 검사라 제곱 거리로 비교해 Sqrt 를 부르지 않는다.
        float advancedSqr = (currentPos - _lastPos).sqrMagnitude;
        _lastPos = currentPos;

        float expectedMin = chargeSpeed * deltaTime * MinAdvanceRatio;
        if (advancedSqr >= expectedMin * expectedMin)
        {
            _hasMoved = true;
            _stalledTime = 0f;
            return false;
        }

        if (!_hasMoved) return false; // 아직 출발도 안 했다

        _stalledTime += deltaTime;
        return _stalledTime >= StallGrace;
    }
}
