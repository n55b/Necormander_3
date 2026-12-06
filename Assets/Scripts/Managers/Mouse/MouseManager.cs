using UnityEngine;
using UnityEngine.InputSystem;

// 던질 때 빼고 마우스 커서는 동일
public enum CursorType { [UnityEngine.InspectorName("기본값")] Default, [UnityEngine.InspectorName("대상 조준")] Targeting }

public class MouseManager : MonoBehaviour
{
    private MouseCursorManager cursorManager;

    [Header("물리 레이어")]
    [SerializeField] LayerMask allyLayer;

    [Header("설정")]
    [SerializeField] CursorType currentType = CursorType.Default;

    [Header("마우스 아래 대상")]
    [SerializeField] GameObject hoverObject = null;

    public GameObject HoverObject => hoverObject;

    private void Awake()
    {
        cursorManager = GetComponent<MouseCursorManager>();
    }

    private void Update()
    {
        DetectObjectUnderMouse();
    }

    private void DetectObjectUnderMouse()
    {
        CursorType newType = CursorType.Default;
        GameObject newHoverObject = null;

        if (Mouse.current != null && PixelViewport.TryPointerToWorld(Mouse.current.position.ReadValue(), out var mousePos))
        {
            var hit = Physics2D.Raycast(mousePos, Vector2.zero, 0f, allyLayer);
            if (hit.collider != null)
            {
                newType = CursorType.Targeting;
                newHoverObject = hit.transform.gameObject;
            }
        }

        // 3. 상태 변화가 있을 때만 업데이트
        if (newType != currentType || newHoverObject != hoverObject)
        {
            currentType = newType;
            hoverObject = newHoverObject;
            cursorManager.UpdateCursor(currentType, hoverObject);
        }
    }
}
