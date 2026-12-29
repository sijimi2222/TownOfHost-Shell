"""スマホ画面の絵を作り直す (Resources/PhoneChat)。Edge で描いて切り分けるだけで、ゲームの素材は使わない"""
import os, subprocess, tempfile, numpy as np, cv2
S = 1.5
K = '#15161c'
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Resources', 'PhoneChat')
def R(x, y, w, h, r, f, s='none', sw=0): return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{f}" stroke="{s}" stroke-width="{sw}"/>'
def button(on):
    return '<g transform="translate(52,52)">' + R(-48, -48, 96, 96, 18, '#fff', K, 7) + R(-38, -38, 76, 76, 11, '#22b573' if on else '#dfe8ea', K, 4) + R(-19, -31, 38, 62, 8, K, K, 2) + R(-14, -24, 28, 42, 3, '#fff') + '<circle cx="0" cy="25" r="3.6" fill="#fff"/><path d="M-9 -16 H9 Q11 -16 11 -14 V-4 Q11 -2 9 -2 H0 L-6 4 V-2 H-9 Q-11 -2 -11 -4 V-14 Q-11 -16 -9 -16 Z" fill="#22b573"/></g>'
art = {
    'Body': (488, 876, R(4, 4, 480, 868, 52, '#17181e', '#000', 5) + R(20, 20, 448, 836, 38, '#eef2f5')),
    'Head': (448, 96, '<path d="M0 96 V38 Q0 0 38 0 H410 Q448 0 448 38 V96 Z" fill="#fff"/>'),
    'Foot': (448, 92, '<path d="M0 0 H448 V54 Q448 92 410 92 H38 Q0 92 0 54 Z" fill="#fff"/><path d="M0 1 H448" stroke="#cfd7dd" stroke-width="2"/>'),
    'Round': (60, 60, R(0, 0, 60, 60, 20, '#fff')),
    'Pill': (54, 54, R(0, 0, 54, 54, 27, '#fff')),
    'Card': (80, 80, R(3, 3, 74, 74, 20, '#fff', K, 5)),
    'Tail': (20, 24, '<path d="M20 4 L2 1 L18 22 Z" fill="#fff"/>'),
    'Circle': (68, 68, f'<circle cx="34" cy="34" r="31" fill="#fff" stroke="{K}" stroke-width="3"/>'),
    'Badge': (40, 40, '<circle cx="20" cy="20" r="17" fill="#ff3b3b" stroke="#fff" stroke-width="3"/>'),
    'Pixel': (8, 8, R(0, 0, 8, 8, 0, '#fff')),
    'Button': (104, 104, button(False)),
    'ButtonOn': (104, 104, button(True)),
    'Back': (40, 52, '<path d="M29 8 L11 26 L29 44" fill="none" stroke="#fff" stroke-width="8" stroke-linecap="round" stroke-linejoin="round"/>'),
    'Cross': (40, 40, '<path d="M8 7 L32 33 M32 7 L8 33" stroke="#fff" stroke-width="7" stroke-linecap="round"/>'),
    'Send': (40, 32, '<path d="M4 3 L36 16 L4 29 L10 16 Z" fill="#fff"/>'),
}
os.makedirs(out, exist_ok=True)
x = 4; y = 4; row = 0; spots = {}; body = ''
for name, (w, h, svg) in art.items():
    if x + w > 1100: x, y, row = 4, y + row + 8, 0
    spots[name] = (x, y, w, h); body += f'<g transform="translate({x},{y})">{svg}</g>'
    x += w + 8; row = max(row, h)
W, H = 1100, y + row + 8
t = tempfile.mkdtemp().replace('\\', '/')
open(t + '/a.html', 'w', encoding='utf-8').write(f'<style>body{{margin:0}}</style><svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" style="display:block">{body}</svg>')
subprocess.run(['C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '--headless=new', '--disable-gpu', f'--user-data-dir={t}/p', '--hide-scrollbars', '--default-background-color=00000000', f'--force-device-scale-factor={S}', f'--window-size={W},{H}', f'--screenshot={t}/a.png', f'file:///{t}/a.html'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=60)
sheet = cv2.imdecode(np.fromfile(t + '/a.png', np.uint8), cv2.IMREAD_UNCHANGED)
assert sheet.shape[2] == 4 and sheet[0, 0, 3] == 0, '背景が透明でない'
for name, (x, y, w, h) in spots.items():
    piece = sheet[round(y * S):round((y + h) * S), round(x * S):round((x + w) * S)].copy()
    clear = piece[..., 3] == 0
    piece[clear] = (255, 255, 255, 0) # 縁が黒くにじまないように
    cv2.imencode('.png', piece, [cv2.IMWRITE_PNG_COMPRESSION, 9])[1].tofile(os.path.join(out, name + '.png'))
    print(name, piece.shape[1], piece.shape[0])
