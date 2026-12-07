using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AstroNuts.Localization
{
    /// <summary>
    /// 로컬라이즈된 평문 텍스트를 받아서, 사전에 등록된 키워드가 문장 속에 있으면
    /// TMP의 &lt;link&gt;/&lt;u&gt;/&lt;color&gt; 태그를 자동으로 씌워준다.
    /// 기획자는 "취약 스택을 소모합니다" 처럼 평문만 쓰면 되고,
    /// 태그를 손으로 넣을 필요가 없다.
    /// </summary>
    public static class KeywordHighlighter
    {
        public static string ApplyTags(string rawText, KeywordDictionary dictionary)
        {
            if (string.IsNullOrEmpty(rawText) || !TryBuild(dictionary, out var terms, out var pattern))
                return rawText;
            return Regex.Replace(rawText, pattern, match => {
                if (!terms.TryGetValue(match.Value, out var entry)) return match.Value;
                string color = ColorUtility.ToHtmlStringRGB(entry.badgeColor);
                // 공용 Sprite Asset에 없는 배지 대신 텍스트 링크만 사용한다.
                string word = string.IsNullOrEmpty(entry.textMotion) ? match.Value : $"<fx={entry.textMotion}>{match.Value}</fx>";
                return $"<link=\"{entry.id}\"><u><color=#{color}>{word}</color></u></link>";
            }, RegexOptions.Singleline);
        }

        /// <summary>
        /// 문장에서 처음 나오는 키워드 하나(X24 D2). 하이라이터와 같은 규칙이라 '충격파' 속 '격파'는 찾지 않는다.
        /// 공용 툴팁의 키워드 부록(CommonTooltipUI.Show)이 쓴다.
        /// </summary>
        public static KeywordEntry FirstKeyword(string text, KeywordDictionary dictionary)
        {
            if (string.IsNullOrEmpty(text) || !TryBuild(dictionary, out var terms, out var pattern)) return null;
            for (var match = Regex.Match(text, pattern, RegexOptions.Singleline); match.Success; match = match.NextMatch())
                if (terms.TryGetValue(match.Value, out var entry)) return entry;
            return null;
        }

        // 지금 언어의 표시 이름 → 항목, 그리고 태그·단어 경계를 지키는 검색식. 두 공개 함수가 같은 규칙을 쓰게 한 곳에서 만든다.
        private static bool TryBuild(KeywordDictionary dictionary, out Dictionary<string, KeywordEntry> terms, out string pattern)
        {
            terms = new Dictionary<string, KeywordEntry>();
            pattern = null;
            if (dictionary == null) return false;
            foreach (var entry in dictionary.entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.id) || entry.displayName == null)
                    continue;

                // 주의: GetLocalizedString()은 테이블이 이미 로드되어 있어야 즉시 값을 반환한다.
                // 초기 로딩 타이밍 이슈가 보이면, LocalizedString.StringChanged 이벤트로
                // 캐싱하는 방식으로 바꿀 것 (KeywordDictionary에 캐시 딕셔너리 추가).
                string surface = entry.displayName.IsEmpty ? null : entry.displayName.GetLocalizedString();
                if (string.IsNullOrEmpty(surface))
                    continue;

                terms.TryAdd(surface, entry);
            }
            if (terms.Count == 0) return false;
            // '충격파' 속 '격파'나 기존 태그를 다시 감싸지 않는다. 한국어 조사는 뒤에 붙을 수 있다.
            string keywords = string.Join("|", terms.Keys.OrderByDescending(s => s.Length).Select(Regex.Escape));
            pattern = @"<link\b[^>]*>.*?</link>|<[^>]+>|(?<![\p{L}\p{N}_])(?:" + keywords + @")(?![A-Za-z0-9_])";
            return true;
        }
    }
}
