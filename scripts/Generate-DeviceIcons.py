"""Render the project's small vector device icons into transparent WPF resources."""
from pathlib import Path
import cairosvg

root = Path(__file__).resolve().parents[1]
variants = [
    ("005_Laptop_Coral", "#EB7185", True),
    ("006_Laptop_Amber", "#E8A23B", True),
    ("007_Laptop_Teal", "#32B6A4", True),
    ("008_Laptop_Purple", "#A581DF", True),
    ("009_OfficePC_Teal", "#32B6A4", False),
]
for name, color, laptop in variants:
    if laptop:
        shapes = '''<rect x="6" y="5" width="20" height="15" rx="1.8" fill="currentColor" fill-opacity=".10"/>
  <path d="M7.8 5H24.2Q26 5 26 6.8V20H6V6.8Q6 5 7.8 5Z"/>
  <path d="M6 20 2.5 25Q2 26.5 4 26.5H28Q30 26.5 29.5 25L26 20Z" fill="currentColor" fill-opacity=".16"/>
  <path d="M13 23.2H19"/>'''
    else:
        shapes = '''<path d="M7 6H25Q27 6 27 8V20Q27 22 25 22H7Q5 22 5 20V8Q5 6 7 6Z M16 22V27 M10 27H22"/>'''
    svg = f'''<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32" color="{color}">
<g fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
  {shapes}
</g>
</svg>
'''
    (root / "assets/device-icons" / f"{name.lower()}.svg").write_text(svg, encoding="utf-8")
    cairosvg.svg2png(bytestring=svg.encode(), write_to=str(root / "Ui/Resources/Icons/000_Device" / f"{name}.png"), output_width=128, output_height=128)
