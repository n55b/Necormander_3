using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class HandPoseCatalog : ScriptableObject
{
    [Serializable]
    public struct Pose
    {
        public Sprite frame, left, right;
        public Vector2 leftOffset, rightOffset;
    }

    public Pose[] poses;
    private Dictionary<Sprite, Pose> byFrame;

    public bool TryGet(Sprite frame, out Pose pose)
    {
        pose = default;
        if (frame == null) return false;
        if (byFrame == null)
        {
            // 지역 사전을 다 채운 뒤 대입한다. 도중에 예외가 나도 반쪽 캐시가 영구히 남지 않게 하고,
            // 같은 frame이 두 번 있으면 뒤 항목이 이긴다. frame이 빈 항목은 찾을 수 없으므로 건너뛴다.
            var map = new Dictionary<Sprite, Pose>(poses != null ? poses.Length : 0);
            if (poses != null)
                foreach (var entry in poses)
                    if (entry.frame != null) map[entry.frame] = entry;
            byFrame = map;
        }
        return byFrame.TryGetValue(frame, out pose);
    }
}
