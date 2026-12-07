#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

internal static class WorkshopUI
{
    public static readonly Color Ink=new Color32(30,29,40,255), Panel=new Color32(47,45,59,255),
        ButtonColor=new Color32(73,64,82,255), Mint=new Color32(145,226,194,255), Paper=new Color32(245,236,221,255);
    // 경고 세 단계: Error = 실패·막힘, Caution = 확인이 필요한 안내, Warn = 확인 필요·글꼴 경고 줄.
    public static readonly Color Error=new Color32(255,140,140,255), Caution=new Color32(252,203,103,255), Warn=new Color32(255,176,64,255);
    public static Canvas Canvas(string name,int order)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
        go.layer=LayerMask.NameToLayer("UI");
        var canvas=go.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.planeDistance=.5f;
        canvas.sortingLayerName="UI"; canvas.sortingOrder=order;
        PixelArtUpscaleRig.BindCanvas(canvas);
        return canvas;
    }
    public static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h)
    {
        var go=new GameObject(name,typeof(RectTransform));
        go.layer=parent.gameObject.layer;
        var rect=(RectTransform)go.transform; rect.SetParent(parent,false);
        rect.pivot=rect.anchorMin=rect.anchorMax=new Vector2(0,1);
        rect.anchoredPosition=new Vector2(x,-y); rect.sizeDelta=new Vector2(w,h);
        return rect;
    }
    public static Image Box(Transform parent,string name,float x,float y,float w,float h,Color color)
    {
        var pic=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
        pic.color=color;
        if (w < PixelViewport.Width || h < PixelViewport.Height) RoundedPlate.ApplyFlat(pic);
        return pic;
    }
    // 그림 한 장(비율 유지, 클릭 통과). Box와 달리 둥근 면 효과를 붙이지 않는다.
    internal static Image Picture(Transform parent,string name,float x,float y,float w,float h,Sprite sprite)
    {
        var pic=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
        pic.sprite=sprite; pic.preserveAspect=true; pic.raycastTarget=false; pic.enabled=sprite!=null;
        return pic;
    }
    // 그림의 불투명 부분만 (x,y)의 size×size 칸 가운데에 맞춘다. 여백이 넓은 그림도 칸을 채운다.
    // 작은 그림은 정수배로 키우고 큰 그림은 정수분의 1로 줄여 픽셀 폭이 고르다(Picture의 비율 유지는 1.5배 같은 배율이 된다).
    // 잘라 보이는 창의 이름이 name이고 그림은 그 안의 "Art"다. sprite가 없으면 만들지 않고 null을 돌려준다.
    internal static Image FitPicture(Transform parent,string name,Sprite sprite,int x,int y,int size)
    {
        if (sprite==null) return null;
        var shown=VisibleRect(sprite);
        int big=Mathf.Max(shown.width,shown.height);
        float k=big<=size ? Mathf.Floor(size/(float)big) : 1f/Mathf.Ceil(big/(float)size);
        int cw=Mathf.Max(1,Mathf.RoundToInt(shown.width*k)), ch=Mathf.Max(1,Mathf.RoundToInt(shown.height*k));
        var window=Rect(parent,name,x+(size-cw)/2,y+(size-ch)/2,cw,ch);
        window.gameObject.AddComponent<RectMask2D>();
        var art=Picture(window,"Art",Mathf.Round(-shown.x*k),Mathf.Round(-(sprite.rect.height-shown.yMax)*k),
            Mathf.Round(sprite.rect.width*k),Mathf.Round(sprite.rect.height*k),sprite);
        art.preserveAspect=false;
        return art;
    }
    private static readonly Dictionary<Sprite,RectInt> visibleRects=new();
    // 도메인 리로드를 끄고 플레이해도 지난 판의 스프라이트·팔레트 캐시를 들고 오지 않게 한다(지금은 리로드가 켜져 있어 규약일 뿐).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCaches() { visibleRects.Clear(); palette=null; }
    // 그림의 불투명 부분(그림 픽셀, 왼쪽 아래 기준). 시트는 읽기 불가라 GPU로 한 번 읽고 캐시한다.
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
        for (int py=0;py<h;py++)
        for (int px=0;px<w;px++)
        {
            if (pixels[py*w+px].a<=8) continue;
            if (px<minX) minX=px; if (px>maxX) maxX=px;
            if (py<minY) minY=py; if (py>maxY) maxY=py;
        }
        return visibleRects[sprite]=maxX<0 ? whole : new RectInt(minX,minY,maxX-minX+1,maxY-minY+1);
    }
    public static Image Frame(Transform parent,string name,float x,float y,float w,float h)
        => UIChrome.Panel(Rect(parent,name,x,y,w,h));

    public static TMP_Text Label(Transform parent,string caption,int x,int y,int w,int h,int size=10)
    {
        var label=Rect(parent,"Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget=false; label.color=Paper; label.textWrappingMode=TextWrappingModes.NoWrap;
        label.overflowMode=TextOverflowModes.Ellipsis; label.alignment=TextAlignmentOptions.MidlineLeft;
        PixelText.Configure(label,size); label.text=caption;
        return label;
    }
    // id는 GameObject 이름이 된다. 검사가 이름으로 누르므로 캡션이 바뀌어도 이름은 고정한다. 생략하면 캡션이 이름이다.
    public static Button Button(Transform parent,string caption,int x,int y,int w,int h,Action action,bool selected=false,string id=null)
    {
        var button=UIChrome.Button(Rect(parent,id ?? caption,x,y,w,h),selected);
        var label=Label(button.transform,caption,2,0,w-4,h); label.alignment=TextAlignmentOptions.Center;
        if (selected) label.color=Ink;
        button.onClick.AddListener(()=>action());
        return button;
    }
    // Every text box in the workshop: a mint outline while it has focus and a visible blinking caret.
    // Unity's default caret is dark grey and disappears against the dark panels.
    internal static void StyleInput(TMP_InputField field)
    {
        // Unity's own caret is placed from font line metrics that the pixel fonts here do not match, so it
        // lands above the box. It is hidden and WorkshopCaret draws one from the glyph positions instead.
        field.customCaretColor=true; field.caretColor=Color.clear; field.caretBlinkRate=.85f;
        field.selectionColor=new Color32(145,226,194,90);
        var outline=Rect(field.transform,"Focus outline",0,0,0,0);
        outline.anchorMin=Vector2.zero; outline.anchorMax=Vector2.one; outline.pivot=new Vector2(.5f,.5f);
        outline.offsetMin=outline.offsetMax=Vector2.zero;
        Edge(new Vector2(0,1),new Vector2(1,1),new Vector2(.5f,1),new Vector2(0,1));
        Edge(new Vector2(0,0),new Vector2(1,0),new Vector2(.5f,0),new Vector2(0,1));
        Edge(new Vector2(0,0),new Vector2(0,1),new Vector2(0,.5f),new Vector2(1,0));
        Edge(new Vector2(1,0),new Vector2(1,1),new Vector2(1,.5f),new Vector2(1,0));
        outline.gameObject.SetActive(field.isFocused);
        field.onSelect.AddListener(_=>outline.gameObject.SetActive(true));
        field.onDeselect.AddListener(_=>outline.gameObject.SetActive(false));
        WrapTextArea(field);
        // The caret object is built when the field is enabled. Fields here get their text component after
        // AddComponent, so the first enable had nothing to attach a caret to; enabling again builds it.
        if (field.enabled && field.gameObject.activeInHierarchy) { field.enabled=false; field.enabled=true; }
        var caret=new GameObject("Text caret",typeof(RectTransform),typeof(Image));
        caret.layer=field.gameObject.layer;
        var bar=(RectTransform)caret.transform; bar.SetParent(field.transform,false);
        // Anchored at the box pivot so anchoredPosition equals the box's local coordinates.
        bar.anchorMin=bar.anchorMax=((RectTransform)field.transform).pivot; bar.pivot=new Vector2(.5f,.5f);
        var image=caret.GetComponent<Image>(); image.color=Color.white; image.raycastTarget=false;
        field.gameObject.AddComponent<WorkshopCaret>().Bind(field,bar);

        void Edge(Vector2 min,Vector2 max,Vector2 pivot,Vector2 size)
        {
            var edge=new GameObject("Edge",typeof(RectTransform),typeof(Image));
            edge.layer=outline.gameObject.layer;
            var rect=(RectTransform)edge.transform; rect.SetParent(outline,false);
            rect.anchorMin=min; rect.anchorMax=max; rect.pivot=pivot;
            rect.anchoredPosition=Vector2.zero; rect.sizeDelta=size;
            var image=edge.GetComponent<Image>(); image.color=Mint; image.raycastTarget=false;
        }
    }

    // Unity scrolls the text so it starts at the left edge of the viewport. The boxes here inset their text a few
    // pixels inside the box, so with the whole box as viewport the text jumped onto the border once edited.
    // An inner "Text area" with the label's own inset becomes the viewport, so the inset is kept, and longer
    // text scrolls inside it instead of spilling over the border.
    private static void WrapTextArea(TMP_InputField field)
    {
        var text=field.textComponent!=null ? field.textComponent.rectTransform : null;
        var box=(RectTransform)field.transform;
        if (text==null || text.parent!=box) return;
        var corners=new Vector3[4]; text.GetWorldCorners(corners);
        Vector2 low=box.InverseTransformPoint(corners[0]), high=box.InverseTransformPoint(corners[2]);
        var bounds=box.rect;
        // Pixel-font glyphs reach about a pixel outside their text rect, so clipping at the text rect cut
        // the first glyph's left column and left it faint. Clipping happens on a slightly larger parent;
        // the text area itself, which Unity aligns the text to, keeps the label's exact rect.
        const float spillX=2, spillY=1;
        var clip=new GameObject("Text clip",typeof(RectTransform),typeof(RectMask2D));
        clip.layer=box.gameObject.layer;
        var clipRect=(RectTransform)clip.transform; clipRect.SetParent(box,false);
        clipRect.SetSiblingIndex(text.GetSiblingIndex());
        clipRect.anchorMin=Vector2.zero; clipRect.anchorMax=Vector2.one; clipRect.pivot=new Vector2(0,1);
        clipRect.offsetMin=new Vector2(low.x-bounds.xMin-spillX,low.y-bounds.yMin-spillY);
        clipRect.offsetMax=new Vector2(high.x-bounds.xMax+spillX,high.y-bounds.yMax+spillY);
        var area=new GameObject("Text area",typeof(RectTransform));
        area.layer=box.gameObject.layer;
        var rect=(RectTransform)area.transform; rect.SetParent(clipRect,false);
        rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one; rect.pivot=new Vector2(0,1);
        rect.offsetMin=new Vector2(spillX,spillY);
        rect.offsetMax=new Vector2(-spillX,-spillY);
        text.SetParent(rect,false);
        text.anchorMin=Vector2.zero; text.anchorMax=Vector2.one; text.pivot=new Vector2(0,1);
        text.offsetMin=text.offsetMax=Vector2.zero;
        // Labels default to an ellipsis, which hid the end of long input and the caret with it. A single-line
        // box now lets the text run on, clipped by the text area and scrolled to keep the caret in view.
        if (field.lineType==TMP_InputField.LineType.SingleLine)
        {
            var label=field.textComponent;
            label.overflowMode=TextOverflowModes.Overflow;
            label.textWrappingMode=TextWrappingModes.NoWrap;
        }
        // Wrapped text starts at the very top of the box, where the tallest glyphs were clipped; leave 2 pixels.
        else text.offsetMax=new Vector2(0,-2);
        field.textViewport=rect;
    }
    // 전체 화면 차단막. click이 있으면 투명 버튼이 되어 누르면 닫는다(목록 팝업). 모달은 click 없이 뒤의 탭·메뉴 클릭만 막는다.
    internal static Image Blocker(Transform parent,Color color,Action click=null)
    {
        var image=Box(parent,"Blocker",0,0,PixelViewport.Width,PixelViewport.Height,color);
        if(click==null) return image;
        var button=image.gameObject.AddComponent<Button>();
        button.transition=Selectable.Transition.None; button.navigation=new Navigation{mode=Navigation.Mode.None};
        button.onClick.AddListener(()=>click());
        return image;
    }

    // ── 값 위젯. 반환값은 자기 표시를 고치는 refresher다. write는 호출하는 화면이 Safe·Refresh로 감싸서 넘긴다. ──

    // 입력칸 하나. 글꼴에 없는 한글은 제작실 입력 글꼴로 대신 그린다.
    internal static TMP_InputField Input(Transform parent,string name,int x,int y,int w,int h,int size=12)
    {
        var box=Frame(parent,name,x,y,w,h);
        var field=box.gameObject.AddComponent<TMP_InputField>();
        field.textViewport=box.rectTransform;
        var label=Label(box.transform,"",4,0,w-8,h,size);
        if(WorkshopTrial.Library!=null) label.GetComponent<PixelText>().UseFaceResolver(WorkshopTrial.Library.FontForInput);
        label.richText=false; field.textComponent=label; field.richText=false;
        StyleInput(field);   // 모든 입력칸: 민트 외곽선과 보이는 커서
        return field;
    }

    // 상세 열: 투명 Image(휠 판정) + RectMask2D + ScrollRect(세로, Clamped, 관성 없음).
    // 휠 한 칸 = 22px(한 행): scrollSensitivity = 22 / 입력 모듈의 scrollDeltaPerTick(LevelWorkshop은 6).
    // moved는 정수로 맞춘 content y를 받는다(비트맵 글자 정렬·스크롤 위치 기록). 오른쪽 2px 막대는 내용이 넘칠 때만 보인다.
    internal static RectTransform Scroll(Transform parent,string id,int x,int y,int w,int h,Action<float> moved,out ScrollRect scroll)
    {
        var view=Box(parent,id,x,y,w,h,Color.clear);
        view.gameObject.AddComponent<RectMask2D>();
        var body=Rect(view.transform,"Content",0,0,w-2,h);
        Box(view.transform,"Scroll bar",w-2,0,2,h,ButtonColor).raycastTarget=false;
        scroll=view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport=view.rectTransform; scroll.content=body; scroll.horizontal=false; scroll.vertical=true;
        scroll.movementType=ScrollRect.MovementType.Clamped; scroll.inertia=false;
        float tick=EventSystem.current!=null && EventSystem.current.currentInputModule is InputSystemUIInputModule module && module.scrollDeltaPerTick>0 ? module.scrollDeltaPerTick : 6;
        scroll.scrollSensitivity=22/tick;
        scroll.onValueChanged.AddListener(_=>
        {
            var p=body.anchoredPosition; float rounded=Mathf.Round(p.y);
            if(rounded!=p.y) body.anchoredPosition=new Vector2(p.x,rounded);
            PlaceBar(body); moved?.Invoke(rounded);
        });
        SetContentHeight(body,h);
        return body;
    }
    internal static void SetContentHeight(RectTransform content,int height)
    {
        content.sizeDelta=new Vector2(content.sizeDelta.x,Mathf.Max(height,((RectTransform)content.parent).rect.height));
        PlaceBar(content);
    }
    private static void PlaceBar(RectTransform content)
    {
        var view=(RectTransform)content.parent; var bar=(RectTransform)view.Find("Scroll bar");
        float h=view.rect.height, total=content.rect.height;
        bar.gameObject.SetActive(total>h);
        if(total<=h) return;
        float size=Mathf.Max(8,Mathf.Round(h*h/total));
        bar.sizeDelta=new Vector2(2,size);
        bar.anchoredPosition=new Vector2(bar.anchoredPosition.x,-Mathf.Round((h-size)*Mathf.Clamp01(content.anchoredPosition.y/(total-h))));
    }

    // [−][값][+] 한 줄(높이 20, −·+는 18px). id 아래에 "−"·"값"·"+"를 만든다. id가 null이면 parent에 바로 둔다(FieldRow: "<경로>/+").
    // 값을 누르면 같은 자리에 "값 입력"을 띄운다. Enter·다른 곳 클릭 = 확정, Esc = 취소. 입력과 step은 표시 단위(read×scale)다.
    // 입력은 WorkshopMath 계산식이다("2*3" → 6). 확정 즉시 값이 보이므로 모든 수치의 큰 입력칸과 달리 Enter 한 번으로 계산과 적용을 함께 한다.
    // Shift ×10, Ctrl ×0.1. 저장값은 [min,max]로 자르고 소수 4자리로 반올림한다.
    // buttons:false는 [−][+] 없이 값 버튼이 칸 전체다(표 보기의 좁은 칸). 누르면 같은 자리에 같은 입력칸이 뜬다.
    internal static Action Stepper(Transform parent,string id,int x,int y,int w,Func<double> read,Action<double> write,
        double step,double min,double max,double scale=1,string format="0.##",bool buttons=true)
    {
        Transform box=parent;
        if(id!=null){ box=Rect(parent,id,x,y,w,20); x=y=0; }
        TMP_Text shown=null;
        void Refresh()=>shown.text=Shown(read()*scale,format);
        void Commit(double display){ write(Math.Round(Math.Clamp(display/scale,min,max),4)); Refresh(); }
        void Nudge(int sign)
        {
            var keys=Keyboard.current;
            double amount=step*(keys!=null && keys.shiftKey.isPressed ? 10 : keys!=null && keys.ctrlKey.isPressed ? .1 : 1);
            Commit(read()*scale+sign*amount);
        }
        int vx=buttons ? x+20 : x, vw=buttons ? w-40 : w;
        if(buttons) Button(box,"−",x,y,18,20,()=>Nudge(-1));
        var value=Button(box,"",vx,y,vw,20,()=>{},false,"값");
        if(buttons) Button(box,"+",x+w-18,y,18,20,()=>Nudge(1));
        shown=value.GetComponentInChildren<TMP_Text>(); PixelText.Configure(shown,12);
        value.onClick.AddListener(()=>
        {
            var field=Input(box,"값 입력",vx,y,vw,20);   // Standard: 계산식(+−×÷·괄호)을 칠 수 있다
            field.SetTextWithoutNotify(shown.text);
            field.onEndEdit.AddListener(text=>
            {
                field.gameObject.SetActive(false); UnityEngine.Object.Destroy(field.gameObject);
                if(!field.wasCanceled && WorkshopMath.TryEvaluate(text,out double typed)) Commit(typed);
            });
            field.Select(); field.ActivateInputField();
        });
        Refresh();
        return Refresh;
    }
    // 스테퍼·원본 칸의 숫자 표시. int 범위 밖(1e10 이상, 허수아비 체력 1e+20)은 지수 꼴 "1E+20"으로 줄여 좁은 칸에 들어가게 한다.
    // int 범위는 그대로 보인다(게임 설정의 배치 시드는 10자리까지 정확해야 한다). 계산식 입력은 지수를 받지 않아 그 칸은 Enter로 바뀌지 않는다.
    internal static string Shown(double v,string format="0.##")=>Math.Abs(v)>=1e10 ? v.ToString("0.##E+0",CultureInfo.InvariantCulture) : v.ToString(format,CultureInfo.InvariantCulture);

    // LightingDebugPanel.Add와 같은 구조(Track/Travel/Handle). 끄는 동안 write만 부르고, refresher는 손잡이만 옮긴다.
    internal static Action Slider(Transform parent,string id,int x,int y,int w,float min,float max,Func<float> read,Action<float> write,bool whole=false)
    {
        var hit=Box(parent,id,x,y,w,14,Color.clear);
        Box(hit.transform,"Track",3,6,w-6,2,ButtonColor).raycastTarget=false;
        var area=Rect(hit.transform,"Travel",3,1,w-6,12);
        var handle=Box(area,"Handle",0,0,4,12,Mint);
        handle.rectTransform.pivot=new Vector2(.5f,.5f);
        handle.rectTransform.sizeDelta=new Vector2(4,-2);
        handle.rectTransform.anchoredPosition=Vector2.zero;
        handle.raycastTarget=false;
        var slider=hit.gameObject.AddComponent<UnityEngine.UI.Slider>();
        slider.targetGraphic=handle; slider.handleRect=handle.rectTransform;
        slider.minValue=min; slider.maxValue=max; slider.wholeNumbers=whole;
        slider.onValueChanged.AddListener(v=>write(v));
        void Refresh()=>slider.SetValueWithoutNotify(read());
        Refresh();
        return Refresh;
    }

    // 버튼 하나. "켜짐"(민트 글자)/"꺼짐". 쓰고 나면 자기 표시를 스스로 고친다(페이지 Refresh가 없는 곳에서도).
    internal static Action Toggle(Transform parent,string id,int x,int y,int w,Func<bool> read,Action<bool> write)
    {
        TMP_Text label=null;
        void Refresh(){ bool on=read(); label.text=on ? "켜짐" : "꺼짐"; label.color=on ? Mint : Paper; }
        label=Button(parent,"",x,y,w,20,()=>{ write(!read()); Refresh(); },false,id).GetComponentInChildren<TMP_Text>();
        Refresh();
        return Refresh;
    }

    // 8개 이하 선택지: 가로 버튼 묶음. 묶음 이름은 id, 버튼 이름은 id+"/"+라벨(id="대상"이면 "대상/모든 적").
    // 선택 표시 면이 달라서 refresher가 묶음 자식을 SetActive(false) 뒤 Destroy하고 다시 만든다(같은 프레임 이름 검색에 옛 버튼이 걸리지 않게).
    // tint(i)가 색을 돌려주면 그 버튼 글자색이다(표 보기의 등급 색). 버튼을 만들 때마다 칠하므로 묶음 자체 refresh 뒤에도 남는다.
    internal static Action Choice(Transform parent,string id,int x,int y,int w,int h,string[] labels,Func<int> read,Action<int> write,Func<int,Color?> tint=null)
    {
        var group=Rect(parent,id,x,y,w,h);
        Action refresh=null;
        refresh=()=>
        {
            var focused=EventSystem.current!=null ? EventSystem.current.currentSelectedGameObject : null;
            string keep=focused!=null && focused.transform.parent==group && group.gameObject.activeInHierarchy ? focused.name : null;   // write가 화면을 다시 그렸으면 옛 묶음이다
            foreach(Transform child in group){ child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
            int current=read(), n=labels.Length, cell=(w-2*(n-1))/n;
            for(int i=0;i<n;i++)
            {
                int index=i;
                var button=Button(group,labels[i],i*(cell+2),0,cell,h,()=>{ write(index); refresh(); },index==current,id+"/"+labels[i]);
                if(tint?.Invoke(index) is Color color) button.GetComponentInChildren<TMP_Text>().color=color;
                if(button.name==keep) button.Select();
            }
        };
        refresh();
        return refresh;
    }

    // 8개 초과: 현재 라벨 버튼 하나. 누르면 overlayParent에 차단막 + 검색칸 + 3열 격자(열 폭 100, 행 20, 쪽당 24개).
    // 오버레이는 하나만 둔다. 바깥 클릭·선택 시 닫히고 Esc는 창 Update가 CloseOverlay()로 닫는다.
    // disabledReason(i)가 null이 아니면 흐리게 보이고, 가리키면 그 이유를 아래 한 줄에 쓴다.
    // caption: 고른 칸이 없을 때(read()<0) 보일 글(▼는 Refresh가 붙인다). 선택지 밖의 지금 값 이름이나 동작 버튼 이름에 쓴다.
    internal static Action Picker(Transform parent,RectTransform overlayParent,string id,int x,int y,int w,string[] labels,
        Func<int> read,Action<int> write,Func<int,string> disabledReason=null,string caption=null)
    {
        TMP_Text label=null;
        void Refresh(){ int i=read(); label.text=(i>=0 && i<labels.Length ? labels[i] : caption ?? "")+" ▼"; }
        void Open()
        {
            const int Columns=3, PerPage=24, BoxX=160, BoxY=51, BoxW=320, BoxH=258;
            var box=Frame(Overlay(overlayParent,id+" 선택"),"Picker",BoxX,BoxY,BoxW,BoxH).rectTransform;
            var search=Input(box,"선택지 검색",8,8,BoxW-16,20);
            var grid=Rect(box,"Grid",8,32,BoxW-16,PerPage/Columns*22);
            var reason=Label(box,"",8,212,BoxW-16,14,8);
            var pageLabel=Label(box,"",8,BoxH-28,80,20,8);
            int current=read();
            var refill=Pager(box,grid,PerPage,0,()=>Enumerable.Range(0,labels.Length).Where(i=>labels[i].IndexOf(search.text,StringComparison.OrdinalIgnoreCase)>=0).ToArray(),(cell,i)=>
            {
                string why=disabledReason?.Invoke(i);
                var option=Button(grid,labels[i],cell%Columns*102,cell/Columns*22,100,20,()=>
                {
                    if(why!=null){ reason.text=why; return; }
                    CloseOverlay(); write(i); Refresh();
                },i==current,id+"/"+labels[i]);
                WorkshopTip.Clipped(option);
                if(why!=null){ option.GetComponentInChildren<TMP_Text>().alpha=.45f; Hover(option,()=>reason.text=why); }
            },BoxW-120,BoxW-60,BoxH-28,52,"선택지 이전","선택지 다음",pageLabel);
            search.onValueChanged.AddListener(_=>refill());
            search.Select(); search.ActivateInputField();
        }
        var picker=Button(parent,"",x,y,w,20,Open,false,id);
        label=picker.GetComponentInChildren<TMP_Text>();
        WorkshopTip.Clipped(picker);   // 칸이 좁아 잘린 선택지는 이름표로 전체를 보인다
        Refresh();
        return Refresh;
    }
    // 그림 고르기 격자(4열×3행, 칸 36px). 버튼 이름은 id+"/"+조각 이름. 고르면 닫힌다.
    internal static void IconPicker(RectTransform overlayParent,string id,Sprite[] options,Func<int> read,Action<int> write)
    {
        const int Columns=4, PerPage=12, Cell=38, BoxW=Columns*Cell+14, BoxH=3*Cell+40, BoxX=(640-BoxW)/2, BoxY=(360-BoxH)/2;
        var box=Frame(Overlay(overlayParent,id+" 선택"),"Icon picker",BoxX,BoxY,BoxW,BoxH).rectTransform;
        var grid=Rect(box,"Grid",8,8,Columns*Cell,3*Cell);
        var pageLabel=Label(box,"",8,BoxH-26,40,20,8);
        int current=read();
        Pager(box,grid,PerPage,Mathf.Max(0,current)/PerPage,()=>Enumerable.Range(0,options.Length).ToArray(),(cell,i)=>
        {
            var option=Button(grid,"",cell%Columns*Cell,cell/Columns*Cell,36,36,()=>{ CloseOverlay(); write(i); },i==current,id+"/"+options[i].name);
            FitPicture(option.transform,"Icon",options[i],2,2,32);
            WorkshopTip.On(option,()=>options[i].name);   // 그림만 있는 칸: 조각 이름은 이름표로
        },BoxW-104,BoxW-54,BoxH-26,46,id+" 이전",id+" 다음",pageLabel);
    }
    // 효과 기준 팔레트(ARTIST/PALETTE → Resources/WorldAtmosphere/necrohanderPalette, 읽기 가능). 칸 (x,y)의 원점은 왼쪽 위다(TextMotionLibrary.PaletteColor와 같다).
    private static Color32[] palette;
    private static int paletteW,paletteH;
    private static bool LoadPalette()
    {
        if(palette!=null) return true;
        var texture=Resources.Load<Texture2D>(WorldAtmosphere.PalettePath);
        if(texture==null || !texture.isReadable) return false;
        paletteW=texture.width; paletteH=texture.height; palette=texture.GetPixels32();
        return true;
    }
    private static Color32 PaletteAt(int x,int y)=>palette[(paletteH-1-y)*paletteW+x];
    // 색 행의 '팔레트 밖' 표시: RGB가 팔레트의 불투명 칸 어느 것과도 같지 않다(알파는 보지 않는다). 팔레트를 못 읽으면 밖이라 하지 않는다.
    internal static bool InPalette(Color color)
    {
        if(!LoadPalette()) return true;
        Color32 c=color;
        return palette.Any(p=>p.a>0 && p.r==c.r && p.g==c.g && p.b==c.b);
    }
    // 색 고르기(200,60,240×240): 팔레트 격자(8,8, 칸 12px, 이름 id+"/x,y", 투명 칸은 비움) — 누르면 RGB만 바꾸고 알파는 그대로 ·
    // 알파 슬라이더(y122) · [고급] 켜짐이면 R·G·B 슬라이더(0~255, y166~) · 견본(176,142) · [닫기](184,218). 고를 때마다 write한다.
    internal static void ColorPicker(RectTransform overlayParent,string id,Func<Color> read,Action<Color> write)
    {
        var box=Frame(Overlay(overlayParent,id+" 선택"),"Color picker",200,60,240,240).rectTransform;
        var shows=new List<Action>();
        void Show(){ foreach(var s in shows) s(); }
        void Set(Color c){ write(c); Show(); }
        if(LoadPalette())
        {
            var grid=Rect(box,"Grid",8,8,paletteW*12,paletteH*12);
            for(int y=0;y<paletteH;y++)
            for(int x=0;x<paletteW;x++)
            {
                Color32 c=PaletteAt(x,y);
                if(c.a==0) continue;
                var cell=Box(grid,id+"/"+x+","+y,x*12,y*12,12,12,c);
                var button=cell.gameObject.AddComponent<Button>(); button.targetGraphic=cell;
                button.onClick.AddListener(()=>{ Color rgb=(Color)c; rgb.a=read().a; Set(rgb); });
                var dot=Box(cell.transform,"선택",4,4,4,4,c.r*.3f+c.g*.59f+c.b*.11f>128 ? Ink : Paper); dot.raycastTarget=false;
                shows.Add(()=>{ Color32 now=read(); dot.gameObject.SetActive(now.r==c.r && now.g==c.g && now.b==c.b); });
            }
        }
        Label(box,"알파",8,122,40,16,8);
        shows.Add(Slider(box,"알파",52,122,140,0,1,()=>read().a,v=>{ var c=read(); c.a=v; Set(c); }));
        var alpha=Label(box,"",196,122,36,16,8);
        shows.Add(()=>alpha.text=Mathf.RoundToInt(read().a*100)+"%");
        var rgbRows=Rect(box,"RGB",8,166,224,48);
        for(int i=0;i<3;i++)
        {
            int channel=i;
            Label(rgbRows,"RGB"[i].ToString(),0,i*16,12,14,8);
            shows.Add(Slider(rgbRows,"RGB"[i].ToString(),14,i*16,170,0,255,()=>Mathf.Round(read()[channel]*255),v=>{ var c=read(); c[channel]=v/255f; Set(c); },true));
            var number=Label(rgbRows,"",188,i*16,36,14,8);
            shows.Add(()=>number.text=Mathf.RoundToInt(read()[channel]*255).ToString(CultureInfo.InvariantCulture));
        }
        rgbRows.gameObject.SetActive(false);
        Label(box,"고급",8,142,30,20,8);
        Toggle(box,"고급",40,142,44,()=>rgbRows.gameObject.activeSelf,on=>rgbRows.gameObject.SetActive(on));
        var swatch=Box(box,"견본",176,142,56,16,read()); swatch.raycastTarget=false;
        shows.Add(()=>swatch.color=read());
        Button(box,"닫기",184,218,48,16,()=>CloseOverlay(),false,id+" 닫기");
        Show();
    }
    // 음원 고르기(120,36,400×288): 검색칸 "음원 검색" · [■ 정지](id "음원 정지") · 10행(▶ "음원/▶/<키>" · 제목 버튼 "음원/<키>" · 길이) · 이전/다음.
    // 제목(Sound/ 아래 경로)이 길어 Picker(3열 100px) 대신 한 줄에 하나고, 고르기 전에 들어 볼 ▶가 있다. 골격(Overlay·Frame·검색)은 Picker와 같고 쪽은 Pager다.
    // 음원이 없는 줄(키 "", 제목 "(없음)")은 ▶·길이가 없다. 고르면 닫고 write(번호).
    internal static void SoundPicker(RectTransform overlayParent,string id,WorkshopCatalog.AssetRef[] options,Func<int> current,Action<int> write)
    {
        const int PerPage=10, BoxW=400, BoxH=288;
        var box=Frame(Overlay(overlayParent,id+" 선택"),"Sound picker",120,36,BoxW,BoxH).rectTransform;
        var search=Input(box,"음원 검색",8,8,300,20);
        Button(box,"■ 정지",316,8,76,20,WorkshopAudition.Stop,false,"음원 정지");
        var list=Rect(box,"List",8,34,BoxW-16,PerPage*22);
        var pageLabel=Label(box,"",8,262,80,20,8);
        int now=current();
        var refill=Pager(box,list,PerPage,Mathf.Max(0,now)/PerPage,
            ()=>Enumerable.Range(0,options.Length).Where(i=>(options[i].title ?? "").IndexOf(search.text,StringComparison.OrdinalIgnoreCase)>=0).ToArray(),(cell,i)=>
        {
            int y=cell*22;
            var option=options[i];
            if(option.asset is AudioClip clip)
            {
                Button(list,"▶",0,y,20,20,()=>WorkshopAudition.Play(clip),false,"음원/▶/"+option.key);
                Label(list,clip.length.ToString("0.00",CultureInfo.InvariantCulture)+"초",324,y,60,20,8);
            }
            var pick=Button(list,option.title,24,y,296,20,()=>{ CloseOverlay(); write(i); },i==now,"음원/"+option.key);
            PixelText.Configure(pick.GetComponentInChildren<TMP_Text>(),8);
            WorkshopTip.Clipped(pick);
        },BoxW-120,BoxW-60,262,52,"음원 이전","음원 다음",pageLabel);
        search.onValueChanged.AddListener(_=>refill());
        search.Select(); search.ActivateInputField();
    }
    // 고르기 창의 쪽 골격(Picker·IconPicker·SoundPicker): list를 비우고 shown()(보일 원소 번호) 중 이 쪽의 원소마다 cell(쪽 안 칸 번호, 원소 번호)을 부른다.
    // "n / m"(pageLabel)과 [이전](prevX)·[다음](nextX)은 y·폭 w로 box에 둔다. 처음 쪽은 startPage, 돌려준 Action은 첫 쪽부터 다시 채운다(검색칸이 바뀔 때).
    private static Action Pager(RectTransform box,Transform list,int perPage,int startPage,Func<int[]> shown,Action<int,int> cell,
        int prevX,int nextX,int y,int w,string prevId,string nextId,TMP_Text pageLabel)
    {
        int pageIndex=startPage;
        void Fill()
        {
            foreach(Transform child in list){ child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
            var items=shown();
            int pages=Math.Max(1,(items.Length+perPage-1)/perPage); pageIndex=Mathf.Clamp(pageIndex,0,pages-1);
            for(int n=pageIndex*perPage;n<Math.Min(items.Length,(pageIndex+1)*perPage);n++) cell(n%perPage,items[n]);
            pageLabel.text=(pageIndex+1)+" / "+pages;
        }
        Button(box,"이전",prevX,y,w,20,()=>{ pageIndex--; Fill(); },false,prevId);
        Button(box,"다음",nextX,y,w,20,()=>{ pageIndex++; Fill(); },false,nextId);
        Fill();
        return ()=>{ pageIndex=0; Fill(); };
    }
    private static GameObject overlay;
    internal static bool OverlayOpen=>overlay!=null;
    // 차단막(바깥 클릭 = 닫기)이 깔린 전체 화면 오버레이. 하나만 둔다. Esc는 창 Update가 CloseOverlay()로 닫는다.
    internal static RectTransform Overlay(RectTransform parent,string name,float shade=.5f)
    {
        CloseOverlay();
        overlay=Rect(parent,name,0,0,PixelViewport.Width,PixelViewport.Height).gameObject;
        Blocker(overlay.transform,new Color(0,0,0,shade),()=>CloseOverlay());
        return (RectTransform)overlay.transform;
    }
    internal static bool CloseOverlay()
    {
        if(overlay==null) return false;
        overlay.SetActive(false); UnityEngine.Object.Destroy(overlay); overlay=null;
        return true;
    }

    // 마우스 올림·키보드 선택 때 부른다(설명 칸).
    internal static void Hover(Component target,Action enter){ var hover=target.gameObject.AddComponent<WorkshopHover>(); hover.enter=hover.select=enter; }
    // 목록 버튼의 방향키·W·S 이동을 끈다. 목록 이동은 페이지 Keys가 맡는다.
    internal static void NoNavigation(Selectable s)=>s.navigation=new Navigation{mode=Navigation.Mode.None};

    internal static void TextPreview(TMP_InputField field, RectTransform parent, int y, int height)
    {
        var panel = Frame(parent,"문구 미리보기",12,y,608,height);
        var label = Label(panel.transform,"",8,2,392,height-4,12);
        label.textWrappingMode = TextWrappingModes.Normal;
        var player = label.gameObject.AddComponent<TMPTextEffectPlayer>();
        void Replay() => player.SetText(field.text);
        field.onValueChanged.AddListener(player.SetText);
        field.resetOnDeActivation = false;
        void Wrap(string open, string close)
        {
            string raw = field.text;
            if (string.IsNullOrEmpty(raw)) return;
            int a = Mathf.Clamp(field.selectionStringAnchorPosition, 0, raw.Length);
            int b = Mathf.Clamp(field.selectionStringFocusPosition, 0, raw.Length);
            int from = a == b ? 0 : Mathf.Min(a,b);
            int to = a == b ? raw.Length : Mathf.Max(a,b);
            field.text = raw.Insert(to,close).Insert(from,open);
            field.selectionStringAnchorPosition = from + open.Length;
            field.selectionStringFocusPosition = to + open.Length;
        }
        int row = (height-4)/2;
        Button(panel.transform,"타이핑",410,2,94,row,()=>Wrap("<type>","</type>"));
        Button(panel.transform,"물결",508,2,94,row,()=>Wrap("<wave>","</wave>"));
        Button(panel.transform,"민트색",410,2+row,94,row,()=>Wrap("<color=#AFDFC9>","</color>"));
        Button(panel.transform,"다시 재생",508,2+row,94,row,Replay);
        // 대사·번역 본문도 정적 아틀라스로 그려지고 제작판은 아틀라스를 다시 굽지 못한다(D1-047). 미리보기 맨 아래 줄에 알린다.
        var glyphs=GlyphLine(panel.transform,8,height-12,392,()=>field.text);
        field.onValueChanged.AddListener(_=>glyphs());
        Replay();
    }

    // 글꼴 경고 줄(Micro 8, 이름 "글꼴 경고"): text에 정적 비트맵 아틀라스에 없는 글자가 있을 때만 보인다. 반환값은 refresher다(만들 때 한 번 부른다).
    // 검사(WorkshopItemCheck·WorkshopMonsterCheck·번역 · 글꼴 경고)가 이 이름으로 찾는다.
    internal static Action GlyphLine(Transform parent,int x,int y,int w,Func<string> text)
    {
        var glyphs=Label(parent,"",x,y,w,12,8);
        glyphs.name="글꼴 경고"; glyphs.color=Warn; glyphs.overflowMode=TextOverflowModes.Truncate;
        if(WorkshopTrial.Library!=null) glyphs.GetComponent<PixelText>().UseFaceResolver(WorkshopTrial.Library.FontForInput);   // 없는 글자를 보여 준다
        void Refresh()
        {
            string missing=PixelText.MissingGlyphs(text());
            glyphs.gameObject.SetActive(missing.Length>0);
            glyphs.text="⚠ 글꼴에 없는 글자: "+missing;
        }
        Refresh();
        return Refresh;
    }

    internal static void TitleButton()
    {
        if (!WorkshopTrial.Available) return;
        var canvas=Canvas("Workshop entry",100);
        Button(canvas.transform,"제작실",548,8,84,20,()=>WorkshopTrial.Open(),id:"레벨 제작실");   // id는 검사 클릭 계약
    }
}

// Right-click on a stepper button steps backwards; Unity buttons only answer the left button.
internal sealed class WorkshopRightClick : MonoBehaviour, IPointerClickHandler
{
    internal Action action;

    public void OnPointerClick(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Right || action == null) return;
        if (TryGetComponent<Selectable>(out var button) && !button.IsInteractable()) return;
        action();
    }
}

// A white blinking bar after the character at the caret, one text line tall wherever it is: in an empty box, at the
// start, while an IME composes (한글 조합) and after a line break. It used to fall back to the whole box height when
// no glyph stood before it, which made it as tall as a two-line box.
internal sealed class WorkshopCaret : MonoBehaviour
{
    // TMP keeps the length of the text being composed private; the box already shows it after the caret, so the caret
    // goes after it. Without the property (another TMP version) the caret stays where Unity puts the insertion point.
    private static readonly System.Reflection.PropertyInfo CompositionLength = typeof(TMP_InputField).GetProperty("compositionLength",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

    private TMP_InputField field;
    private RectTransform bar;
    private int lastPosition = -1;
    private float blinkStart;

    internal void Bind(TMP_InputField input, RectTransform caret)
    {
        field = input; bar = caret;
        bar.gameObject.SetActive(false);
    }

    // Read by the self check: the bar's rect in the box's local space, null while it is not drawn.
    internal Rect? CheckBar => bar != null && bar.gameObject.activeSelf
        ? new Rect(bar.anchoredPosition - bar.sizeDelta * .5f, bar.sizeDelta) : (Rect?)null;

    private static int Composing(TMP_InputField input)
    {
        try { return CompositionLength != null ? Mathf.Max(0, (int)CompositionLength.GetValue(input)) : 0; }
        catch (Exception) { return 0; }
    }

    private void LateUpdate()
    {
        if (field == null || bar == null) return;
        bool show = field.isFocused && field.selectionAnchorPosition == field.selectionFocusPosition;
        if (!show) { bar.gameObject.SetActive(false); lastPosition = -1; return; }
        int position = Mathf.Clamp(field.stringPosition, 0, field.text.Length) + Composing(field);
        if (position != lastPosition) { lastPosition = position; blinkStart = Time.unscaledTime; }
        bool on = (Time.unscaledTime - blinkStart) % 1.06f < .6f;
        bar.gameObject.SetActive(on);
        if (!on) return;
        Place(position);
    }

    private void Place(int position)
    {
        var text = field.textComponent;
        var box = (RectTransform)field.transform;
        var info = text.textInfo;
        Vector3 Local(Vector3 point) => box.InverseTransformPoint(text.transform.TransformPoint(point));
        int count = info?.characterCount ?? 0;
        position = Mathf.Min(position, count);
        var area = text.rectTransform.rect;
        float x = Local(new Vector3(area.xMin + text.margin.x, 0, 0)).x + 1;
        int lineNumber = 0;
        if (count > 0 && position == 0) { x = Local(info.characterInfo[0].bottomLeft).x; lineNumber = info.characterInfo[0].lineNumber; }
        else if (count > 0)
        {
            var character = info.characterInfo[position - 1];
            lineNumber = character.lineNumber;
            // After a line break the caret starts the next line.
            if (character.character == '\n' && lineNumber + 1 < info.lineCount)
            {
                // Same x as the caret at the very start: the left of what follows on the new line (TMP keeps an end marker there).
                lineNumber++;
                if (position < count) x = Local(info.characterInfo[position].bottomLeft).x;
            }
            else x = Local(new Vector3(character.xAdvance, 0, 0)).x + 1;
        }

        // One line tall: the line's ascender to descender, widened to any glyph on that line that reaches past them
        // (a fallback face). Without line data (nothing laid out yet) it keeps the old box-sized bar.
        var rect = box.rect;
        float high = rect.yMax - 3, low = rect.yMin + 3;
        if (info != null && lineNumber < info.lineCount)
        {
            var line = info.lineInfo[lineNumber];
            float top = line.ascender, bottom = line.descender;
            for (int i = line.firstCharacterIndex; i <= line.lastCharacterIndex && i < count; i++)
            {
                var glyph = info.characterInfo[i];
                if (!glyph.isVisible) continue;
                top = Mathf.Max(top, glyph.topLeft.y); bottom = Mathf.Min(bottom, glyph.bottomLeft.y - 1);
            }
            if (top > bottom) { high = Local(new Vector3(0, top, 0)).y + 1; low = Local(new Vector3(0, bottom, 0)).y; }
        }
        high = Mathf.Min(high, rect.yMax - 1); low = Mathf.Max(low, rect.yMin + 1);
        x = Mathf.Clamp(x, rect.xMin + 2, rect.xMax - 2);
        bar.anchoredPosition = new Vector2(Mathf.Round(x) + .5f, (high + low) * .5f);
        bar.sizeDelta = new Vector2(1, Mathf.Max(6, high - low));
    }
}

#endif
