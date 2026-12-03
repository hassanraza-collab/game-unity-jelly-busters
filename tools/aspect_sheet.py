import sys
from PIL import Image, ImageDraw
names=["9x20","9x19.5","9x16","10x16","2x3","3x4"]; kind=sys.argv[1]; out=sys.argv[2]
H=560; ims=[]
for n in names:
    a=Image.open(f'Logs/aspect/{n}_{kind}.png').convert('RGB'); w=int(a.width*H/a.height); ims.append((n,a.resize((w,H),Image.LANCZOS)))
W=sum(i.width for _,i in ims)+10*len(ims)
o=Image.new('RGB',(W,H+20),(30,30,30)); d=ImageDraw.Draw(o); x=0
for n,i in ims: o.paste(i,(x,20)); d.text((x+4,4),n,fill=(255,255,0)); x+=i.width+10
o.save(out)
