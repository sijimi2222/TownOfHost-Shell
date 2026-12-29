"""卓球台の絵 (Resources/PingPong/*.png) を作る。Edge の画面なし表示で SVG を PNG にするだけで、外の素材は使わない。
遠近は Modules/PingPong/PingPongRules.cs の Project と同じ数字にする。使い方: python -X utf8 make_art.py"""
import math, os, subprocess, sys, tempfile
F='font-family="Meiryo UI, Yu Gothic UI, sans-serif" font-weight="700"'
W,H=1600,900
# --- 遠近 ---
CY,CZ,P,FL=1.32,-1.55,math.radians(33),1010
def pj(x,y,z):
    dy,dz=y-CY,z-CZ
    v=dy*math.cos(P)+dz*math.sin(P); d=-dy*math.sin(P)+dz*math.cos(P)
    return W/2+x*FL/d, 610-v*FL/d, FL/d
def poly(pts,fill,stroke='#15161c',sw=6,extra=''):
    return f'<polygon points="{" ".join(f"{a:.1f},{b:.1f}" for a,b,*_ in (pj(*p) for p in pts))}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" stroke-linejoin="round" {extra}/>'
def paddle(x,y,s,rot,c,dk,op=1):
    return f'''<g transform="translate({x},{y}) rotate({rot}) scale({s})" opacity="{op}" stroke="#15161c" stroke-width="7" stroke-linejoin="round">
<path d="M-15 82 L-19 168 Q0 180 19 168 L15 82 Z" fill="#e9b765"/><path d="M-8 100 L-10 164" stroke="#c48e3f" stroke-width="6"/>
<path d="M0 -100 C58 -100 94 -56 94 -4 C94 48 62 72 34 82 Q26 86 24 96 H-24 Q-26 86 -34 82 C-62 72 -94 48 -94 -4 C-94 -56 -58 -100 0 -100 Z" fill="{c}"/>
<path d="M-24 93 Q-26 84 -34 80 C-62 70 -91 46 -91 -4 C-91 -40 -76 -70 -50 -86 C-70 -30 -40 60 24 93 Z" fill="{dk}" stroke="none" opacity=".6"/>
<path d="M22 -76 Q56 -62 62 -24" fill="none" stroke="#fff" stroke-width="9" stroke-linecap="round" opacity=".55"/></g>'''
TW, TL, TH = 0.78, 2.74, 0.76
HZ = 316

def svg(w, h, body, view=None, scale=1.0):
    vx, vy, vw, vh = view or (0, 0, w, h)
    return round(vw * scale), round(vh * scale), f'<svg xmlns="http://www.w3.org/2000/svg" width="{round(vw*scale)}" height="{round(vh*scale)}" viewBox="{vx} {vy} {vw} {vh}" style="display:block">{body}</svg>'

def room():  # 横長のスマホでも端が切れないように、左右へ 400 ずつ広く描く
    s = ['<defs><linearGradient id="fl" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#39475a"/><stop offset="1" stop-color="#5f7288"/></linearGradient></defs>']
    s.append(f'<rect x="-400" width="2400" height="{HZ}" fill="#46566b"/><rect x="-400" y="{HZ-26}" width="2400" height="26" fill="#313d4e"/>')
    for x in (-330, 70, 470, 870, 1270, 1670):
        s.append(f'<rect x="{x}" y="60" width="260" height="170" rx="34" fill="#0b0e1a" stroke="#15161c" stroke-width="8"/>')
        for k in range(11): s.append(f'<circle cx="{x+26+(k*97+x*3)%206}" cy="{84+(k*k*29+k*17+x)%122}" r="{1.6+k%3}" fill="#fff" opacity=".85"/>')
        s.append(f'<path d="M{x+34} 214 L{x+112} 78" stroke="#fff" stroke-width="14" opacity=".09"/>')
    for x in (0, 400, 800, 1200, 1600): s.append(f'<rect x="{x-17}" y="-10" width="34" height="{HZ+10}" fill="#38465a" stroke="#15161c" stroke-width="6"/>')
    s.append(f'<rect x="-400" y="{HZ}" width="2400" height="{H-HZ}" fill="url(#fl)"/><path d="M-400 {HZ} H2000" stroke="#15161c" stroke-width="7"/>')
    fy = -TH
    for i in range(-13, 14):
        a = pj(i*.62, fy, -.55); b = pj(i*.62, fy, 5.2); s.append(f'<path d="M{a[0]:.0f} {a[1]:.0f} L{b[0]:.0f} {b[1]:.0f}" stroke="#2f3b4b" stroke-width="4" opacity=".55"/>')
    for z in (-.2, .2, .6, 1.2, 1.9, 2.7, 3.6, 4.6): s.append(f'<path d="M-400 {pj(0,fy,z)[1]:.0f} H2000" stroke="#2f3b4b" stroke-width="4" opacity=".55"/>')
    s.append('<g stroke="#15161c" stroke-width="6" stroke-linejoin="round"><g transform="translate(0,130)"><path d="M96 330 L230 300 L300 326 L300 440 L166 474 L96 440 Z" fill="#8a9a5b"/><path d="M96 330 L166 356 L300 326 M166 356 V474" fill="none"/><path d="M1370 320 h150 v130 h-150 z" fill="#b5774a"/><path d="M1370 350 h150 M1430 320 v130" /></g></g>')
    s.append(poly([(-TW-.06, fy, 0), (TW+.06, fy, 0), (TW+.06, fy, TL), (-TW-.06, fy, TL)], '#1b2430', 'none', 0, 'opacity=".28"'))
    return svg(2400, 900, ''.join(s), (-400, 0, 2400, 900), .75)

def table():
    s = []; t = -.075; m = .035
    s.append(poly([(-TW,t,0),(TW,t,0),(TW,0,0),(-TW,0,0)], '#123a7a', sw=8)); s.append(poly([(-TW,0,0),(TW,0,0),(TW,0,TL),(-TW,0,TL)], '#fff', sw=8))
    for x0, x1 in ((-TW+m,-.012),(.012,TW-m)): s.append(poly([(x0,0,m),(x1,0,m),(x1,0,TL-m),(x0,0,TL-m)], '#2b6fd6', 'none', 0))
    s.append(poly([(-TW+m,0,m),(-TW+.34,0,m),(-TW+.62,0,TL-m),(-TW+.3,0,TL-m)], '#fff', 'none', 0, 'opacity=".08"'))
    nz = TL/2; s.append(poly([(-TW,0,nz-.10),(TW,0,nz-.10),(TW,0,nz),(-TW,0,nz)], '#0d2f66', 'none', 0, 'opacity=".35"'))
    return svg(0, 0, ''.join(s), (400, 300, 800, 490))

def net():
    s = []; nz, nh, nx = TL/2, .17, TW+.13
    a, b, c, d = pj(-nx,nh,nz), pj(nx,nh,nz), pj(nx,0,nz), pj(-nx,0,nz)
    s.append(poly([(-nx,nh,nz),(nx,nh,nz),(nx,0,nz),(-nx,0,nz)], '#dfe9f5', '#15161c', 5, 'fill-opacity=".34"'))
    n = 46
    for i in range(1, n): x = -nx+2*nx*i/n; p, q = pj(x,nh,nz), pj(x,0,nz); s.append(f'<path d="M{p[0]:.1f} {p[1]:.1f} V{q[1]:.1f}" stroke="#223" stroke-width="1.6" opacity=".6"/>')
    for i in range(1, 5): y = nh*i/5; p, q = pj(-nx,y,nz), pj(nx,y,nz); s.append(f'<path d="M{p[0]:.1f} {p[1]:.1f} H{q[0]:.1f}" stroke="#223" stroke-width="1.6" opacity=".6"/>')
    s.append(f'<path d="M{a[0]:.0f} {a[1]:.0f} H{b[0]:.0f}" stroke="#15161c" stroke-width="17" stroke-linecap="round"/><path d="M{a[0]:.0f} {a[1]:.0f} H{b[0]:.0f}" stroke="#fff" stroke-width="9" stroke-linecap="round"/>')
    for q, r in ((a,d),(b,c)): s.append(f'<path d="M{q[0]:.0f} {q[1]-6:.0f} V{r[1]+8:.0f}" stroke="#15161c" stroke-width="22" stroke-linecap="round"/><path d="M{q[0]:.0f} {q[1]-6:.0f} V{r[1]+8:.0f}" stroke="#e04848" stroke-width="11" stroke-linecap="round"/>')
    return svg(0, 0, ''.join(s), (480, 370, 640, 120))

def bat(c, dk): return svg(0, 0, paddle(0, 0, 1.24, 0, c, dk), (-130, -140, 260, 370))
def ball(): return svg(0, 0, '<circle cx="32" cy="32" r="27" fill="#fff" stroke="#15161c" stroke-width="7"/><path d="M17 44 A20 20 0 0 0 48 43" fill="none" stroke="#c9d3de" stroke-width="8" stroke-linecap="round"/>', (0, 0, 64, 64))
def dot(): return svg(0, 0, '<circle cx="32" cy="32" r="31" fill="#fff"/>', (0, 0, 64, 64))
def score(): return svg(0, 0, '<rect x="4" y="4" width="420" height="86" rx="22" fill="#15161c"/><rect x="12" y="12" width="196" height="70" rx="16" fill="#e2342f"/><rect x="220" y="12" width="196" height="70" rx="16" fill="#2f55e0"/>', (0, 0, 428, 94))
def close(): return svg(0, 0, '<rect x="4" y="4" width="208" height="82" rx="22" fill="#e9eef2" stroke="#15161c" stroke-width="8"/><circle cx="50" cy="45" r="21" fill="#e2342f"/><path d="M42 37 L58 53 M58 37 L42 53" stroke="#fff" stroke-width="7" stroke-linecap="round"/>', (0, 0, 216, 90))
def panel(): return svg(0, 0, '<rect x="0" y="0" width="96" height="60" rx="18" fill="#15161c" opacity=".82"/>', (0, 0, 96, 60))
def button(): return svg(0, 0, '<rect x="6" y="6" width="148" height="148" rx="26" fill="#e9eef2" stroke="#15161c" stroke-width="8"/>' + paddle(76, 58, .42, 28, '#e2342f', '#96161c') + '<circle cx="118" cy="40" r="11" fill="#fff" stroke="#15161c" stroke-width="5"/>', (0, 0, 160, 160), 1.5)
def lobby(): return svg(0, 0, '<ellipse cx="800" cy="640" rx="330" ry="40" fill="#000" opacity=".25"/><g stroke="#15161c" stroke-width="8" stroke-linejoin="round"><path d="M560 590 v66 M1040 590 v66" stroke-width="22"/><path d="M500 560 H1100 V592 H500 Z" fill="#123a7a"/><path d="M560 420 H1040 L1100 560 H500 Z" fill="#fff"/><path d="M572 430 H1028 L1080 550 H520 Z" fill="#2b6fd6" stroke="none"/><path d="M546 489 H1054" stroke="#fff" stroke-width="6"/><path d="M800 396 L800 392 V556" stroke-width="20"/><path d="M800 396 V552" stroke="#e8eef6" stroke-width="9"/></g>', (460, 380, 680, 310))

EDGE = "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
here = os.path.dirname(os.path.abspath(__file__)).replace('\\', '/')
out = os.path.normpath(here + '/../../Resources/PingPong').replace('\\', '/')
parts = dict(Room=room(), Table=table(), Net=net(), BatRed=bat('#e2342f', '#96161c'), BatBlue=bat('#2f55e0', '#16298f'), Ball=ball(), Dot=dot(), Score=score(), Close=close(), Panel=panel(), Button=button(), Lobby=lobby())
if __name__ == '__main__':
    os.makedirs(out, exist_ok=True)
    # 1枚の紙に並べて1回だけ撮り、部品ごとに切る (ブラウザーを何度も立ち上げない)
    import cv2
    tmp = tempfile.mkdtemp().replace('\\', '/')
    y = 0; at = {}; body = []; W2 = 1800
    for name, (w, h, code) in parts.items():
        at[name] = (0, y, w, h); body.append(f'<div style="position:absolute;left:0;top:{y}px">{code}</div>'); y += h + 4
    open(tmp + '/a.html', 'w', encoding='utf-8').write('<meta charset="utf-8"><style>body{margin:0;background:transparent}</style>' + ''.join(body))
    subprocess.run([EDGE, '--headless=new', '--disable-gpu', f'--user-data-dir={tmp}/prof', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000', f'--window-size={W2},{y}', f'--screenshot={tmp}/a.png', f'file:///{tmp}/a.html'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=40)
    sheet = cv2.imread(tmp + '/a.png', cv2.IMREAD_UNCHANGED)
    assert sheet is not None and sheet.shape == (y, W2, 4), sheet is not None and sheet.shape
    for name, (x, top, w, h) in at.items():
        cv2.imwrite(f'{out}/{name}.png', sheet[top:top+h, x:x+w], [cv2.IMWRITE_PNG_COMPRESSION, 9])
        print(name, w, h, os.path.getsize(f'{out}/{name}.png'))
