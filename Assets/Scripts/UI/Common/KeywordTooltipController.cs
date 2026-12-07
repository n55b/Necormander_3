using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using AstroNuts.Localization;

namespace AstroNuts.UI
{
    /// <summary>
    /// TMP 텍스트 위에서 마우스가 키워드(<link> 태그) 위에 있는지 감지해서
    /// 공용 시스템인 CommonTooltipUI를 호출합니다. 키워드 호버의 유일한 경로다(X24-13: 보상 카드 설명도 이것을 붙인다).
    /// 텍스트의 Raycast Target이 켜져 있어야 이벤트를 받고, 스크롤 뷰포트의 RectMask2D가 가린 글자는 레이캐스트에서 빠진다.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class KeywordTooltipController : MonoBehaviour, IPointerEnterHandler, IPointerMoveHandler, IPointerExitHandler
    {
        [SerializeField] private KeywordDictionary dictionary;
        [SerializeField] private Camera uiCamera; // Screen Space - Overlay 캔버스면 비워두세요.

        private TMP_Text _text;
        private int _lastLinkIndex = -1;

        public void OnPointerEnter(PointerEventData eventData) => OnPointerMove(eventData);

        private void Awake()
        {
            _text = GetComponent<TMP_Text>();
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            // 전역 공용 툴팁이 씬에 없으면 아무것도 하지 않습니다.
            if (CommonTooltipUI.Instance == null) return;

            // eventData.position은 입력 모듈(ViewportPointProcessor)이 이미 렌더 타깃 좌표로 바꿔 준다. PointerForCanvas를 다시 쓰지 않는다.
            Camera camera = uiCamera != null ? uiCamera : PixelViewport.CanvasCamera(_text.canvas);
            int linkIndex = TMP_TextUtilities.FindIntersectingLink(_text, eventData.position, camera);

            // 같은 키워드 위에 머물고 있고 툴팁도 아직 내 것이면 다시 띄우지 않는다. 다른 곳이 닫았으면 다시 연다(X24-16).
            if (linkIndex == _lastLinkIndex && CommonTooltipUI.Instance.IsShownBy(this))
                return;

            _lastLinkIndex = linkIndex;

            // 마우스가 링크가 없는 일반 글자 위로 갔다면 툴팁을 끕니다.
            if (linkIndex == -1)
            {
                CommonTooltipUI.Instance.Hide(this);
                return;
            }

            TMP_LinkInfo linkInfo = _text.textInfo.linkInfo[linkIndex];
            string keywordId = linkInfo.GetLinkID();
            KeywordEntry entry = dictionary != null ? dictionary.GetById(keywordId) : null;

            // 사전에 없는 엉뚱한 링크 ID라면 무시하고 끕니다.
            if (entry == null)
            {
                CommonTooltipUI.Instance.Hide(this);
                return;
            }

            // 공용 툴팁에서 로케일을 적용할 수 있도록 LocalizedString을 전달한다.
            TooltipData data = new TooltipData();
            data.localizedTitle = entry.displayName;
            data.localizedDescription = entry.description;
            data.titleColor = entry.badgeColor; // 사전에 기획자가 지정해둔 타이틀 색상 반영
            
            data.type = "키워드"; 

            CommonTooltipUI.Instance.Show(data, this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _lastLinkIndex = -1;
            if (CommonTooltipUI.Instance != null) 
                CommonTooltipUI.Instance.Hide(this);
        }

        private void OnDisable()
        {
            _lastLinkIndex = -1;
            if (CommonTooltipUI.Instance != null) 
                CommonTooltipUI.Instance.Hide(this);
        }
    }
}
