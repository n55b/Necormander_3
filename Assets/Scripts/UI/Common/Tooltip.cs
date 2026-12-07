using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

public class Tooltip : MonoBehaviour
{
    // Object.name을 가리지 않도록 title이다. caption은 가격 대신 '분해 중' 진행 문구 등 둘째 줄에 쓴다.
    // 프리팹에는 옛 키 'name'·'price'로 저장돼 있다.
    [SerializeField, FormerlySerializedAs("name")] public TextMeshProUGUI title;
    [SerializeField, FormerlySerializedAs("price")] public TextMeshProUGUI caption;
}
