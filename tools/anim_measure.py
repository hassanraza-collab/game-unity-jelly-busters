"""Per-frame measurements of a UI transition in a screen recording (real game or our Editor capture).
usage: python tools/anim_measure.py video.mp4 start_s dur_s [mode]
mode popup: beige panel bounding box (popup body) + backdrop luminance at a corner strip.
mode tab:   x of the active (wide, lighter) tab and luminance profile of the nav bar.
Frames are decoded at their native timestamps (screenrecord is variable-rate)."""
import sys, subprocess, re, os, tempfile, glob
import numpy as np
from PIL import Image
FF = r"C:/Program Files/BlueStacks_nxt/ffmpeg.exe"
vid, ss, dur = sys.argv[1], float(sys.argv[2]), float(sys.argv[3]); mode = sys.argv[4] if len(sys.argv) > 4 else "popup"
if '*' in vid:                      # our Editor frame sequence: NAME_*.png at 60 fps of game time
    files = sorted(glob.glob(vid)); ts = [i / 60 for i in range(len(files))]
else:
  d = tempfile.mkdtemp()
  r = subprocess.run([FF, "-hide_banner", "-i", vid, "-ss", str(ss), "-t", str(dur), "-vf", "showinfo", "-vsync", "0", os.path.join(d, "f_%04d.png")], capture_output=True, text=True)
  ts = [float(m) for m in re.findall(r"pts_time:([0-9.]+)", r.stderr)]
  files = sorted(glob.glob(os.path.join(d, "f_*.png")))
prev = None
for t, f in zip(ts, files):
    a = np.asarray(Image.open(f).convert("RGB")).astype(int); H, W, _ = a.shape
    R, G, B = a[..., 0], a[..., 1], a[..., 2]
    if mode == "popup":
        beige = (R > 235) & (G > 215) & (B > 175) & (B < 245) & (R > B + 12)
        ys, xs = np.nonzero(beige[int(H*0.08):int(H*0.9)])
        bg = a[int(H*0.93):int(H*0.97), :int(W*0.08)].mean()
        if len(xs) > 500:
            x0, x1 = np.percentile(xs, [1, 99]); y0, y1 = np.percentile(ys, [1, 99]); y0 += H*0.08; y1 += H*0.08
            print(f"{t:6.3f}  bg {bg:6.1f}  panel w {x1-x0:5.0f} h {y1-y0:5.0f} cx {(x0+x1)/2:5.0f} cy {(y0+y1)/2:5.0f}  px {len(xs)}")
        else:
            print(f"{t:6.3f}  bg {bg:6.1f}  (no panel)")
    else:
        bar = a[int(H*0.885):H]
        diff = 0 if prev is None else np.abs(a - prev).mean()
        # each tab column brightness at the icon row; the active tab is the wide one: find the lightest blue band
        lum = bar.mean(axis=(0, 2))
        cols = [lum[int(W*i/45):int(W*(i+1)/45)].mean() for i in range(45)]
        page = a[int(H*0.3):int(H*0.32)].mean(axis=(0, 2))
        # page edge: where the page row changes most sharply
        edge = int(np.argmax(np.abs(np.diff(page.astype(float))))) 
        print(f"{t:6.3f} diff {diff:5.1f} pageEdge {edge:4d} bar " + "".join("#" if c > np.mean(cols) + 8 else "." for c in cols))
    prev = a
