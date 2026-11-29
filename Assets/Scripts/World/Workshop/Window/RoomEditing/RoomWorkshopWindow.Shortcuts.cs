#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

// Shortcut actions (copy and paste, nudging) and the effects toggle. The keys and the help card live in Keymap.cs.
public sealed partial class RoomWorkshopWindow
{
    private void CopySelection()
    {
        clipboard.Clear();
        var root = catalog.FindRoom(Doc.template).room.transform;
        foreach (string key in selection)
        {
            var entry = Doc.pieces.Find(p => p.id == key);
            string id = !string.IsNullOrEmpty(entry?.catalog) ? entry.catalog : null;
#if UNITY_EDITOR
            if (id == null)
            {
                var node = WorkshopCatalog.Resolve(root, key);
                var source = node != null ? UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(node.gameObject) : null;
                id = source != null ? Array.Find(catalog.pieces, p => p.prefab == source)?.id : null;
            }
#endif
            var placed = preview.Pieces.FirstOrDefault(p => p.Key == key).Value;
            if (id != null && placed != null) clipboard.Add((id, preview.Local(placed.position)));
        }
        Say(clipboard.Count > 0 ? clipboard.Count + "개 복사 · Ctrl+V 붙여넣기" : "복사할 수 있는 배치물이 없습니다.");
    }

    private void PasteClipboard()
    {
        if (clipboard.Count == 0) { Say("먼저 Ctrl+C로 배치물을 복사하세요."); return; }
        EndStroke();
        before = Doc.Serialize();
        selection.Clear();
        float step = CellLocal;
        foreach (var (id, local) in clipboard)
        {
            string key = Guid.NewGuid().ToString("N");
            Doc.pieces.Add(new WorkshopRoom.Piece { id = key, catalog = id, local = local + new Vector3(step, -step, 0) });
            selection.Add(key);
        }
        for (int i = 0; i < clipboard.Count; i++) clipboard[i] = (clipboard[i].catalog, clipboard[i].local + new Vector3(step, -step, 0));
        EndStroke(); Rebuild();
    }

    private void Nudge(Vector2 direction, bool fine)
    {
        if (selection.Count == 0) return;
        EndStroke();
        before = Doc.Serialize();
        float step = snapMode == 2 ? CellLocal * .5f : CellLocal;
        var delta = (Vector3)(direction * (fine ? step * .25f : step));
        foreach (var piece in preview.Pieces)
        {
            if (!selection.Contains(piece.Key)) continue;
            var next = preview.Local(piece.Value.position) + delta;
            if (snapMode > 0 && !fine) next = SnapLocal(next);
            next.z = 0;
            piece.Value.position = preview.World(next);
            EditPiece(piece.Key).local = next;
            preview.Land(piece.Key, fine ? .35f : .6f);
        }
        preview.PositionOutlines();
        EndStroke();
    }

    // The 효과 button below the map; there is no key for it.
    private void ToggleJuice()
    {
        WorkshopPreview.Juice = !WorkshopPreview.Juice;
        Draw(page);
        Say(WorkshopPreview.Juice ? "편집 효과 켬" : "편집 효과 끔");
    }
}
#endif
