"""Convert the approved PNG to a multi-resolution Windows icon (requires Pillow)."""
from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parents[1]
with Image.open(root / 'assets' / 'app-icon.png') as source:
    source.convert('RGBA').save(
        root / 'assets' / 'app.ico', format='ICO',
        sizes=[(n, n) for n in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
print('Created assets/app.ico')
