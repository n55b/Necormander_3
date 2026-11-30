#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

public sealed partial class RoomWorkshopWindow
{
    private readonly Dictionary<string,Texture2D> thumbnails = new();
    private int palettePage;
    private bool drawer;
    private string paletteQuery="";
    private string roomQuery="";

    // The Windows creator edits DATA content only. Rooms are prefabs, so they are made inside the Unity editor.
    private const string RoomsNeedEditor = "방 편집은 Unity 에디터의 레벨 제작실에서만 할 수 있습니다.";

    private void DrawDesk(string previousControl)
    {
        bool project = ProjectContentStore.Authoring;
        WorkshopUI.Frame(content, "Rooms", 8, 38, 624, 197);
        WorkshopUI.Label(content, "방 편집", 20, 47, 300, 26, 15);
        WorkshopUI.Label(content, RoomsNeedEditor, 20, 80, 600, 22);
        WorkshopUI.Label(content, "이 제작 도구에서는 게임 설정, 수치, 대사, 번역, 아트를 편집합니다.", 20, 104, 600, 22).color = WorkshopUI.Mint;
        if (!project)
            WorkshopUI.Label(content, "먼저 처음 화면의 프로젝트 연결로 체크아웃 폴더를 연결해 주세요.", 20, 140, 600, 22);

        WorkshopUI.Frame(content, "Level tools", 8, 243, 624, 84);
        WorkshopUI.Label(content, "층·튜토리얼·마을은 게임 설정에서, 수치·대사·번역·아트는 처음 화면의 카드에서 엽니다.", 20, 249, 600, 22);
        Button focus = Btn("게임 설정", 20, 279, 150, 30, () => Navigate(Page.Game));
        Btn("처음 화면", 178, 279, 150, 30, () => Navigate(Page.Home));
        if (previousControl != null)
        {
            var previous = content.Find(previousControl)?.GetComponent<Button>();
            if (previous != null && previous.interactable) focus = previous;
        }
        focus?.Select();
    }

    private void RoomThumbnail(WorkshopCatalog.Template room,int x,int y,int size=48)
    {
        if (room==null || room.room==null) return;
        if (!thumbnails.TryGetValue(room.id,out var texture))
        {
            var ground=WorkshopCatalog.Map(room.room.transform,0);
            if (ground==null) return;
            var wall=WorkshopCatalog.Map(room.room.transform,1);
            var b=ground.cellBounds;
            const int side=48;
            float scale=Mathf.Max(b.size.x,b.size.y,1)/(float)(side-4);
            var pixels=new Color32[side*side];
            for (int v=0;v<side;v++)
            for (int u=0;u<side;u++)
            {
                var cell=Vector3Int.FloorToInt(b.center+new Vector3((u-23.5f)*scale,(v-23.5f)*scale,0));
                cell.z=0;
                pixels[v*side+u]=wall!=null && wall.HasTile(cell) ? new Color32(153,128,154,255) :
                    ground.HasTile(cell) ? new Color32(99,160,146,255) : new Color32(37,34,47,255);
            }
            foreach(var anchor in room.room.GetComponentsInChildren<RoomAnchor>(true))
            {
                Vector3 p=ground.WorldToCell(anchor.transform.position)-b.center;
                int u=Mathf.Clamp(Mathf.RoundToInt(23.5f+p.x/scale),1,side-2);
                int v=Mathf.Clamp(Mathf.RoundToInt(23.5f+p.y/scale),1,side-2);
                for(int i=-1;i<=1;i++) for(int j=-1;j<=1;j++) pixels[(v+i)*side+u+j]=WorkshopUI.Paper;
            }
            texture=new Texture2D(side,side,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            texture.SetPixels32(pixels); texture.Apply(false,true); thumbnails.Add(room.id,texture);
        }
        var image=WorkshopUI.Rect(content,"Room footprint",x,y,size,size).gameObject.AddComponent<RawImage>();
        image.texture=texture; image.raycastTarget=false;
    }

    // One list for every kind of material, with tabs. Picking an entry switches to the tool that places it, like the strip.
    // Entries are pictures only: the name shows in a tag beside the pointer, and right-click pins or unpins (★).
    private const int SheetCell = 17, SlotSize = 32, ListTop = 86, ListBottom = 290;
    private void DrawPalette()
    {
        bool choosingSet=paletteKind==3 && tool==Tool.Prop && scatter;
        var entries=PaletteEntries(paletteKind);
        int count=entries.Count(e=>MatchesQuery(e.title));
        WorkshopUI.Frame(content,"Materials",StripX,54,MapAreaWidth,WorkshopPreview.Height);
        int[] tabX={16,52,88,114,150};
        int[] tabW={34,34,24,34,34};
        for(int k=0;k<PaletteKinds.Length;k++)
        {
            int kind=k;
            int x=k==AllKind ? 430 : tabX[k], w=k==AllKind ? 46 : tabW[k];
            Btn(PaletteKinds[k],x,60,w,22,()=>{paletteKind=kind;palettePage=0;Draw(page);},paletteKind==k).name="재료 종류 "+PaletteKinds[k];
        }
        // Search sits at the right end, after the kind tabs. An empty search (Enter) or × clears it.
        var search=Input("재료 검색어",paletteQuery,200,60,176,22);
        search.GetComponent<Image>().color=WorkshopUI.ButtonColor;
        void Filter() {paletteQuery=search.text.Trim();palettePage=0;Draw(page);}
        search.onSubmit.AddListener(_=>Filter());
        if(paletteQuery.Length>0) Btn("×",358,63,16,16,()=>{paletteQuery="";palettePage=0;Draw(page);}).name="검색어 지우기";
        Btn("검색",380,60,46,22,Filter);
        var current=CurrentMaterial;
        // Enemies get bigger slots: there are few of them and their art is larger.
        var pages=paletteKind==1 ? SheetPages(entries,current) :
            SlotPages(entries.Where(e=>MatchesQuery(e.title)).ToList(),current,choosingSet,paletteKind==2 ? 48 : SlotSize,paletteKind==AllKind);
        palettePage=Mathf.Clamp(palettePage,0,Mathf.Max(0,pages.Count-1));
        if(count==0 && paletteKind!=1) WorkshopUI.Label(content,"일치하는 재료가 없습니다.",20,115,445,26,12);
        if(pages.Count>0) pages[palettePage]();
        Btn("이전 재료",16,292,80,22,()=>{palettePage--;Draw(page);}).interactable=palettePage>0;
        Btn("다음 재료",100,292,80,22,()=>{palettePage++;Draw(page);}).interactable=palettePage+1<pages.Count;
        WorkshopUI.Label(content,(palettePage+1)+" / "+Mathf.Max(1,pages.Count),190,292,60,22);
        string total=paletteQuery.Length>0 ? count+" / "+entries.Count+"개" : entries.Count+"개";
        WorkshopUI.Label(content,choosingSet ? "흩뿌릴 소품 "+scatterSet.Count+"종" : PaletteKinds[paletteKind]+" "+total,254,292,130,22);
        Btn("닫기",392,292,80,22,()=>{drawer=false;Draw(page);});
    }

    private bool MatchesQuery(string title) => paletteQuery.Length==0 || title.IndexOf(paletteQuery,StringComparison.OrdinalIgnoreCase)>=0;

    // Auto tiles, enemies and props: a grid of picture slots (13 × 6 per page at the usual size).
    private List<Action> SlotPages(List<(QuickMaterial material,string title,Sprite sprite)> matches,QuickMaterial? current,bool choosingSet,int size,bool showKind=false)
    {
        int pitch=size+2, columns=(MapAreaWidth-20+2)/pitch, rows=(ListBottom-ListTop+2)/pitch, perPage=columns*rows;
        var pages=new List<Action>();
        for(int first=0;first<matches.Count;first+=perPage)
        {
            int start=first;
            pages.Add(()=>{
                int x0=StripX+(MapAreaWidth-(columns*pitch-2))/2, y0=ListTop+(ListBottom-ListTop-(rows*pitch-2))/2;
                for(int slot=start;slot<Math.Min(matches.Count,start+perPage);slot++)
                {
                    var (material,title,sprite)=matches[slot];
                    int n=slot-start, x=x0+n%columns*pitch, y=y0+n/columns*pitch;
                    int member=material.kind=='p' ? Array.FindIndex(props,p=>p.id==material.id) : -1;
                    bool chosen=choosingSet ? scatterSet.Contains(member) : current.HasValue && current.Value.Same(material);
                    var button=Btn("",x,y,size,size,()=>{
                        // While scattering, each click adds or removes a prop from the set and the list stays open.
                        if (choosingSet) {ToggleScatterMember(member);Draw(page);return;}
                        UseQuick(material);
                    },chosen,"재료 "+title);
                    SlotPicture(button.transform,sprite,size);
                    MaterialSlot(button,material,!choosingSet,showKind);
                    HintOn(button,choosingSet ? "클릭 흩뿌릴 소품에 넣기 · 빼기" : "클릭 고르기  ·  우클릭 ★ 고정");
                    if(!choosingSet && IsFavorite(material)) FavoriteMark(button.transform,size);
                }
            });
        }
        return pages;
    }

    // Plain tiles cut from a grid sheet keep the sheet's layout, so edges and corners sit beside their neighbours
    // as in a tile palette. Search dims the tiles that do not match instead of moving the rest.
    private List<Action> SheetPages(List<(QuickMaterial material,string title,Sprite sprite)> entries,QuickMaterial? current)
    {
        // Once the catalog carries the Unity tile palette, the tab copies that instead of the raw sheet.
        if(catalog.paletteCells is { Length: >0 }) return PalettePages(entries,current);
        var sheets=new List<(Texture texture,List<(QuickMaterial material,string title,Sprite sprite,int col,int row)> cells)>();
        var loose=new List<(QuickMaterial material,string title,Sprite sprite)>();
        // Slices are not always on a clean 16-pixel grid (the field sheet has 1-pixel gutters and a few uneven cuts),
        // so the step between neighbouring slices is measured: the most common gap between their positions.
        foreach(var group in entries.Where(e=>e.sprite!=null && e.sprite.texture!=null && e.sprite.rect.width<=SheetCell && e.sprite.rect.height<=SheetCell)
                    .GroupBy(e=>e.sprite.texture))
        {
            var list=group.ToList();
            float stepX=Step(list.Select(e=>e.sprite.rect.x)), stepY=Step(list.Select(e=>e.sprite.rect.y));
            float minX=list.Min(e=>e.sprite.rect.x), minY=list.Min(e=>e.sprite.rect.y);
            var cells=new List<(QuickMaterial,string,Sprite,int,int)>();
            var taken=new HashSet<Vector2Int>();
            foreach(var e in list)
            {
                var at=new Vector2Int(Mathf.RoundToInt((e.sprite.rect.x-minX)/stepX),Mathf.RoundToInt((e.sprite.rect.y-minY)/stepY));
                if(taken.Add(at)) cells.Add((e.material,e.title,e.sprite,at.x,at.y)); else loose.Add(e);
            }
            sheets.Add((group.Key,cells));
        }
        loose.AddRange(entries.Where(e=>e.sprite==null || e.sprite.texture==null || e.sprite.rect.width>SheetCell || e.sprite.rect.height>SheetCell));
        const int rowsPerPage=(ListBottom-ListTop)/SheetCell;
        var pages=new List<Action>();
        foreach(var (_,cells) in sheets)
        {
            int columns=cells.Max(c=>c.col)+1, top=cells.Max(c=>c.row), bottom=cells.Min(c=>c.row);
            for(int from=top;from>=bottom;from-=rowsPerPage)
            {
                int high=from, rows=Mathf.Min(rowsPerPage,from-bottom+1);
                pages.Add(()=>{
                    int width=columns*SheetCell-1, height=rows*SheetCell-1;
                    int x0=StripX+(MapAreaWidth-width)/2, y0=ListTop+(ListBottom-ListTop-height)/2;
                    Plain(content,"Sheet backdrop",x0-2,y0-2,width+4,height+4,new Color32(22,21,30,255));
                    var chosen=new List<Vector2Int>();
                    foreach(var (material,title,sprite,col,row) in cells)
                    {
                        if(row>high || row<=high-rows) continue;
                        int x=x0+col*SheetCell, y=y0+(high-row)*SheetCell;
                        if(TileCell(material,title,sprite,x,y,current)) chosen.Add(new Vector2Int(x,y));
                    }
                    foreach(var at in chosen) ChosenFrame(at.x,at.y);
                });
            }
        }
        if(loose.Count>0) pages.AddRange(SlotPages(loose.Where(e=>MatchesQuery(e.title)).ToList(),current,false,SlotSize));
        return pages;
    }

    // The Unity tile palette as it looks in the editor: 16-pixel cells side by side, laid out as the palette is.
    // Tiles that a room uses but no palette holds follow on a page of picture slots.
    private const int PaletteTop = 84, PaletteBottom = 292, PaletteCellSize = 16;
    private List<Action> PalettePages(List<(QuickMaterial material,string title,Sprite sprite)> entries,QuickMaterial? current)
    {
        var byId=new Dictionary<string,(QuickMaterial material,string title,Sprite sprite)>();
        foreach(var e in entries) byId.TryAdd(e.material.id,e);
        var placed=new HashSet<string>();
        var pages=new List<Action>();
        const int rowsPerPage=(PaletteBottom-PaletteTop)/PaletteCellSize;
        foreach(var palette in catalog.paletteCells.Where(c=>byId.ContainsKey(c.tile)).GroupBy(c=>c.palette))
        {
            var cells=palette.ToList();
            foreach(var c in cells) placed.Add(c.tile);
            int columns=cells.Max(c=>c.x)+1, height=cells.Max(c=>c.y)+1;
            for(int first=0;first<height;first+=rowsPerPage)
            {
                int top=first, rows=Mathf.Min(rowsPerPage,height-first);
                pages.Add(()=>{
                    int width=columns*PaletteCellSize, tall=rows*PaletteCellSize;
                    int x0=StripX+(MapAreaWidth-width)/2, y0=PaletteTop+(PaletteBottom-PaletteTop-tall)/2;
                    Plain(content,"Palette backdrop",x0-1,y0-1,width+2,tall+2,new Color32(22,21,30,255));
                    var chosen=new List<Vector2Int>();
                    foreach(var c in cells)
                    {
                        if(c.y<top || c.y>=top+rows) continue;
                        var (material,title,sprite)=byId[c.tile];
                        int x=x0+c.x*PaletteCellSize, y=y0+(c.y-top)*PaletteCellSize;
                        if(TileCell(material,title,sprite,x,y,current)) chosen.Add(new Vector2Int(x,y));
                    }
                    foreach(var at in chosen) ChosenFrame(at.x,at.y);
                });
            }
        }
        var rest=entries.Where(e=>!placed.Contains(e.material.id) && MatchesQuery(e.title)).ToList();
        if(rest.Count>0) pages.AddRange(SlotPages(rest,current,false,SlotSize));
        return pages;
    }

    // One 16-pixel tile: click picks it, right-click pins it, the pointer lights it and shows its name.
    // Returns whether it is the tile in use; the caller frames those last so neighbours do not cover the frame.
    private bool TileCell(QuickMaterial material,string title,Sprite sprite,int x,int y,QuickMaterial? current)
    {
        var cell=WorkshopUI.Rect(content,"재료 "+title,x,y,16,16);
        var picture=cell.gameObject.AddComponent<Image>();
        picture.sprite=sprite;
        if(!MatchesQuery(title)) picture.color=new Color(1,1,1,.22f);
        var button=cell.gameObject.AddComponent<Button>();
        button.transition=Selectable.Transition.None; button.targetGraphic=picture;
        button.onClick.AddListener(()=>Safe(()=>UseQuick(material)));
        var glow=Plain(cell,"Hover",0,0,16,16,new Color(1,1,1,.3f));
        glow.enabled=false;
        MaterialSlot(button,material,true).glow=glow;
        HintOn(button,"클릭 고르기  ·  우클릭 ★ 고정");
        if(IsFavorite(material)) FavoriteMark(cell,16);
        return current.HasValue && current.Value.Same(material);
    }

    // A mint frame drawn on top, so the chosen tile shows even when search dims it.
    private void ChosenFrame(int x,int y)
    {
        Plain(content,"Chosen",x-1,y-1,18,1,WorkshopUI.Mint); Plain(content,"Chosen",x-1,y+16,18,1,WorkshopUI.Mint);
        Plain(content,"Chosen",x-1,y,1,16,WorkshopUI.Mint); Plain(content,"Chosen",x+16,y,1,16,WorkshopUI.Mint);
    }

    private static float Step(IEnumerable<float> positions)
    {
        var sorted=positions.Select(Mathf.RoundToInt).Distinct().OrderBy(p=>p).ToList();
        var gaps=sorted.Zip(sorted.Skip(1),(a,b)=>b-a).Where(g=>g>=8).ToList();
        return gaps.Count==0 ? SheetCell : gaps.GroupBy(g=>g).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).First().Key;
    }

    // Name tag (read when the pointer arrives, so a renamed asset shows its new name) and right-click ★.
    // showKind puts the kind in front of the name ("적 · ..."), for the 전체 list where kinds sit side by side.
    private WorkshopTip MaterialSlot(Button button,QuickMaterial material,bool pinnable,bool showKind=false)
    {
        if(pinnable) button.gameObject.AddComponent<WorkshopRightClick>().action=()=>Safe(()=>{ToggleFavorite(material);Draw(page);});
        return WorkshopTip.On(button,()=>(showKind ? KindName(material)+" · " : "")+QuickTitle(material));
    }

    private string KindName(QuickMaterial m) => m.kind switch
    {
        't' => "타일",
        'e' => "적",
        _ => props.FirstOrDefault(p=>p.id==m.id)?.trap==true ? "함정" : "소품"
    };

    private static Image Plain(Transform parent,string name,int x,int y,int w,int h,Color color)
    {
        var image=WorkshopUI.Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
        image.color=color; image.raycastTarget=false;
        return image;
    }

    // Pinned materials: the strip's yellow ★ on a slot, a small yellow corner on a 16-pixel sheet cell.
    private static void FavoriteMark(Transform slot,int size)
    {
        if (size>=SlotSize)
        {
            var star=WorkshopUI.Label(slot,"★",size-12,0,12,12);
            star.color=new Color32(252,203,103,255);
            return;
        }
        Plain(slot,"Pinned edge",size-5,0,5,5,WorkshopUI.Ink);
        Plain(slot,"Pinned",size-4,0,4,4,new Color32(252,203,103,255));
    }

    // Only the drawn part of the art is fitted, so figures with wide transparent margins still fill the slot.
    // Small art is enlarged by whole steps and large art reduced by whole steps, so pixels stay even.
    private static void SlotPicture(Transform slot,Sprite sprite,int box)
    {
        if (sprite==null) return;
        var shown=VisibleRect(sprite);
        int inner=box-4, big=Mathf.Max(shown.width,shown.height);
        float k=big<=inner ? Mathf.Floor(inner/(float)big) : 1f/Mathf.Ceil(big/(float)inner);
        int cw=Mathf.Max(1,Mathf.RoundToInt(shown.width*k)), ch=Mathf.Max(1,Mathf.RoundToInt(shown.height*k));
        var window=WorkshopUI.Rect(slot,"Sample",(box-cw)/2,(box-ch)/2,cw,ch);
        window.gameObject.AddComponent<RectMask2D>();
        var art=WorkshopUI.Picture(window,"Art",Mathf.Round(-shown.x*k),Mathf.Round(-(sprite.rect.height-shown.yMax)*k),
            Mathf.Round(sprite.rect.width*k),Mathf.Round(sprite.rect.height*k),sprite);
        art.preserveAspect=false;
    }

    private static readonly Dictionary<Sprite,RectInt> visibleRects=new();
    // The opaque part of a sprite, in sprite pixels from its bottom-left. Read once through the GPU, since sheets are not readable.
    private static RectInt VisibleRect(Sprite sprite)
    {
        if (visibleRects.TryGetValue(sprite,out var known)) return known;
        var r=sprite.rect;
        int w=Mathf.RoundToInt(r.width), h=Mathf.RoundToInt(r.height);
        var whole=new RectInt(0,0,w,h);
        var texture=sprite.texture;
        if (texture==null || w<=0 || h<=0 || w*h>512*512) return visibleRects[sprite]=whole;
        var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
        var previous=RenderTexture.active;
        Graphics.Blit(texture,target,new Vector2(r.width/texture.width,r.height/texture.height),new Vector2(r.x/texture.width,r.y/texture.height));
        RenderTexture.active=target;
        var copy=new Texture2D(w,h,TextureFormat.RGBA32,false);
        copy.ReadPixels(new Rect(0,0,w,h),0,0);
        RenderTexture.active=previous;
        RenderTexture.ReleaseTemporary(target);
        var pixels=copy.GetPixels32();
        UnityEngine.Object.Destroy(copy);
        int minX=w,minY=h,maxX=-1,maxY=-1;
        for (int y=0;y<h;y++)
        for (int x=0;x<w;x++)
        {
            if (pixels[y*w+x].a<=8) continue;
            if (x<minX) minX=x; if (x>maxX) maxX=x;
            if (y<minY) minY=y; if (y>maxY) maxY=y;
        }
        return visibleRects[sprite]=maxX<0 ? whole : new RectInt(minX,minY,maxX-minX+1,maxY-minY+1);
    }

    // Tiles follow the palette order when the list matches the tool (recent first, tiles of this room next).
    private List<(QuickMaterial material,string title,Sprite sprite)> PaletteEntries(int kind)
    {
        var list=new List<(QuickMaterial,string,Sprite)>();
        if(kind<=1)
        {
            bool terrain=kind==0;
            IEnumerable<WorkshopCatalog.TileEntry> tiles=KindOfTool==kind ? palette :
                catalog.tiles.Where(t=>t.tile!=null && (t.tile is WorkshopTerrainTile)==terrain)
                    .OrderBy(t=>RecentRank(t.id)).ThenBy(t=>t.tile.name,StringComparer.Ordinal).ThenBy(t=>t.id,StringComparer.Ordinal);
            foreach(var t in tiles) list.Add((new QuickMaterial('t',t.id,terrain ? -1 : layer),t.Title,t.Sample));
        }
        else if(kind==AllKind)
        {
            // Enemies, then props, then traps.
            foreach(var p in enemies) list.Add(PieceEntry('e',p));
            foreach(var p in props.Where(piece=>!piece.trap)) list.Add(PieceEntry('p',p));
            foreach(var p in props.Where(piece=>piece.trap)) list.Add(PieceEntry('p',p));
        }
        else
            foreach(var p in kind==2 ? enemies : props.Where(piece=>piece.trap==(kind==4)))
                list.Add(PieceEntry(kind==2 ? 'e' : 'p',p));
        return list;
    }

    private static (QuickMaterial,string,Sprite) PieceEntry(char kind,WorkshopCatalog.Piece p) =>
        (new QuickMaterial(kind,p.id),p.prefab.name,p.prefab.GetComponentInChildren<SpriteRenderer>(true)?.sprite);

    private static void ShowMaterial(Button button,Sprite sprite,int width,int height,int labelWidth,int rowHeight)
    {
        if (sprite==null) return;
        var label=button.GetComponentInChildren<TMP_Text>();
        label.rectTransform.anchoredPosition=new Vector2(width+6,0);
        label.rectTransform.sizeDelta=new Vector2(labelWidth,rowHeight);
        label.alignment=TextAlignmentOptions.MidlineLeft;
        var icon=WorkshopUI.Rect(button.transform,"Sample",3,(rowHeight-height)/2,width,height).gameObject.AddComponent<Image>();
        icon.sprite=sprite; icon.preserveAspect=true; icon.raycastTarget=false;
    }

    private TMP_InputField nameField;
    private void NameField()
    {
        WorkshopUI.Label(content,"방 이름",9,31,41,21);
        var field=WorkshopUI.Frame(content,"방 이름",51,31,183,21);
        nameField=field.gameObject.AddComponent<TMP_InputField>();
        var label=WorkshopUI.Label(field.transform,"",5,0,173,21,12);
        label.GetComponent<PixelText>().UseFaceResolver(catalog.FontForInput);
        nameField.textViewport=(RectTransform)field.transform;
        nameField.textComponent=label;
        nameField.characterLimit=64; nameField.richText=false;
        nameField.SetTextWithoutNotify(Doc.title);
        WorkshopUI.StyleInput(nameField);
        nameField.onEndEdit.AddListener(value=>Safe(()=>{
            string next=value.Trim();
            if(next.Length==0) {nameField.SetTextWithoutNotify(Doc.title);return;}
            if(next==Doc.title) return;
            before=Doc.Serialize(); Doc.title=next; EndStroke();
        }));
    }
}
#endif
