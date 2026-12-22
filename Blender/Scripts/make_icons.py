# Writes the 5 material icons as white line-art SVGs (64x64), tinted later by rarity colour.
import math, os, sys
out = sys.argv[1]
W = 'stroke="#fff" stroke-width="2.6" stroke-linejoin="round" stroke-linecap="round"'
F = lambda a: f'fill="#fff" fill-opacity="{a}"'

def gear_fragment(cx, cy, r0, r1, a0, a1, teeth_step):
    # Outer teeth from a0 to a1 (degrees), then a jagged break back through the centre.
    pts = []
    a = a0
    while a < a1 - 1e-6:
        for da, r in ((0, r0), (3, r1), (teeth_step - 6, r1), (teeth_step - 3, r0)):
            t = math.radians(a + da)
            pts.append((cx + r * math.cos(t), cy + r * math.sin(t)))
        a += teeth_step
    t = math.radians(a1)
    pts.append((cx + r0 * math.cos(t), cy + r0 * math.sin(t)))
    # jagged break
    pts += [(cx + 9, cy - 9), (cx + 6, cy - 4), (cx + 11, cy + 1), (cx + 6, cy + 6), (cx + 9, cy + 11)]
    return "M" + " L".join(f"{x:.1f},{y:.1f}" for x, y in pts) + " Z"

icons = {}
g = gear_fragment(27, 27, 14, 19, 95, 300, 34)
icons["Scrap"] = f'''
<path d="{g}" {F(0.14)} {W}/>
<circle cx="27" cy="27" r="5" fill="none" {W}/>
<path d="M36,40 L50,34 L57,44 L53,48 L55,55 L41,57 L38,50 Z" {F(0.14)} {W}/>
<circle cx="46" cy="44" r="1.6" fill="#fff"/><circle cx="50" cy="51" r="1.6" fill="#fff"/>
<circle cx="18" cy="34" r="1.3" fill="#fff" fill-opacity="0.7"/><circle cx="21" cy="19" r="1" fill="#fff" fill-opacity="0.7"/>
<circle cx="43" cy="52" r="1" fill="#fff" fill-opacity="0.7"/>'''

icons["Alloy"] = f'''
<path d="M10,46 L16,34 L42,34 L48,46 Z" {F(0.18)} {W}/>
<path d="M16,34 L24,25 L50,25 L42,34 Z" {F(0.30)} {W}/>
<path d="M42,34 L50,25 L55,37 L48,46 Z" {F(0.10)} {W}/>
<path d="M20,40 L36,40" {W} stroke-opacity="0.6"/>'''

icons["Crystal"] = f'''
<path d="M32,5 L51,32 L32,59 L13,32 Z" {F(0.14)} {W}/>
<path d="M13,32 L32,24 L51,32 M32,5 L32,24 M32,24 L32,59" fill="none" {W} stroke-opacity="0.7"/>
<path d="M22,32 L32,24 L42,32 L32,50 Z" {F(0.22)} stroke="none"/>'''

icons["PlasmaCell"] = f'''
<rect x="27" y="7" width="10" height="5" rx="1" {F(0.3)} {W}/>
<rect x="20" y="12" width="24" height="44" rx="4" {F(0.10)} {W}/>
<rect x="26" y="19" width="12" height="30" rx="2" {F(0.55)} stroke="none"/>
<path d="M26,27 L38,27 M26,35 L38,35 M26,43 L38,43" stroke="#0B1118" stroke-width="1.6" stroke-opacity="0.5"/>
<path d="M33,20 L29,33 L35,33 L31,47" fill="none" stroke="#fff" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>'''

icons["VoidCore"] = f'''
<circle cx="32" cy="32" r="21" fill="none" stroke="#fff" stroke-width="1.4" stroke-opacity="0.35" stroke-dasharray="3 4"/>
<g transform="rotate(-18 32 32)">
<path d="M5,32 A27,8 0 0 1 59,32" fill="none" {W} stroke-opacity="0.55"/>
</g>
<circle cx="32" cy="32" r="15" fill="none" stroke="#fff" stroke-width="3" stroke-opacity="0.25"/>
<circle cx="32" cy="32" r="12" fill="#000" fill-opacity="0.85" {W}/>
<g transform="rotate(-18 32 32)">
<path d="M59,32 A27,8 0 0 1 5,32" fill="none" {W}/>
</g>'''

os.makedirs(out, exist_ok=True)
for name, body in icons.items():
    with open(os.path.join(out, name + ".svg"), "w") as f:
        f.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64">{body}\n</svg>\n')
print("ok", list(icons))
