"""Exports all app icon assets (src/Assets) and the README logo (docs/images) from the SVG sources here. Usage: python export.py"""
import io, os, cairosvg
from PIL import Image
HERE=os.path.dirname(os.path.abspath(__file__)); SRC=HERE; A=os.path.abspath(os.path.join(HERE,".."))  # src/Assets
ROOT=os.path.abspath(os.path.join(HERE,"..","..",".."))  # repository root
def svg(name,size):
    return Image.open(io.BytesIO(cairosvg.svg2png(url=os.path.join(SRC,name),output_width=size,output_height=size))).convert("RGBA")
def tile(s): return svg("logo-small.svg" if s<=48 else "logo.svg", s)
def canvas(w,h,logo_px,name="logo.svg"):
    c=Image.new("RGBA",(w,h),(0,0,0,0)); l=svg(name,logo_px)
    c.paste(l,((w-logo_px)//2,(h-logo_px)//2),l); return c
scales=[100,125,150,200,400]
def sc(b,s): return round(b*s/100)
for s in scales:
    tile(sc(44,s)).save(f"{A}/Square44x44Logo.scale-{s}.png")
    canvas(sc(150,s),sc(150,s),sc(100,s)).save(f"{A}/Square150x150Logo.scale-{s}.png")
    canvas(sc(310,s),sc(150,s),sc(100,s)).save(f"{A}/Wide310x150Logo.scale-{s}.png")
    canvas(sc(620,s),sc(300,s),sc(160,s)).save(f"{A}/SplashScreen.scale-{s}.png")
    svg("glyph-small-dark.svg",sc(24,s)).save(f"{A}/LockScreenLogo.scale-{s}.png")
for t in [16,20,24,30,32,36,40,48,60,64,72,80,96,256]:
    small=t<=32
    tile(t).save(f"{A}/Square44x44Logo.targetsize-{t}.png")
    svg("glyph-small-dark.svg" if small else "glyph-dark.svg",t).save(f"{A}/Square44x44Logo.targetsize-{t}_altform-unplated.png")
    svg("glyph-small-light.svg" if small else "glyph-light.svg",t).save(f"{A}/Square44x44Logo.targetsize-{t}_altform-lightunplated.png")
tile(100).save(f"{A}/StoreLogo.png")  # unqualified name, so no scale-* variants
svg("logo-small.svg",108).save(f"{A}/AppLogo.png")  # app window header (36 px, sharp up to 300 %)
ico=[16,20,24,32,40,48,64,256]
imgs=[tile(s) for s in ico]
imgs[-1].save(f"{A}/AppIcon.ico",format="ICO",sizes=[(s,s) for s in ico],append_images=imgs[:-1])
tile(512).save(os.path.join(ROOT,"docs","images","logo.png"))
print("done")
