"""Cuts the real Shop cards, coin grid and offer popups out of BlueStacks captures (docs/reference/ui/rec) with the
background keyed out by flood fill from the crop border (navy list background or the dark popup dim)."""
import numpy as np
from PIL import Image
from collections import deque
R='docs/reference/ui/rec/'; O='Assets/Resources/Art/Shop/'
def cut(src, box, out, isbg):
    a=np.asarray(Image.open(R+src).convert('RGBA')).copy()[box[1]:box[3], box[0]:box[2]]
    h,w,_=a.shape; seen=np.zeros((h,w),bool); q=deque()
    for x in range(w): q.append((0,x)); q.append((h-1,x))
    for y in range(h): q.append((y,0)); q.append((y,w-1))
    rgb=a[...,:3].astype(int); bg=isbg(rgb)
    while q:
        y,x=q.popleft()
        if seen[y,x] or not bg[y,x]: continue
        seen[y,x]=True
        if y>0: q.append((y-1,x))
        if y<h-1: q.append((y+1,x))
        if x>0: q.append((y,x-1))
        if x<w-1: q.append((y,x+1))
    a[...,3]=np.where(seen,0,255).astype('uint8')
    # soften the 1-px fringe
    edge=(~seen)&(np.roll(seen,1,0)|np.roll(seen,-1,0)|np.roll(seen,1,1)|np.roll(seen,-1,1))
    a[...,3][edge]=150
    Image.fromarray(a).save(O+out); print(out, a.shape[1], a.shape[0])
navy=lambda c: (c[...,2]>55)&(c[...,2]<150)&(c[...,0]<45)&(c[...,1]<80)
dark=lambda c: c.sum(-1)<200
cut('pop_coinplus.png',(100,192,800,560),'Card_Welcome.png',dark)
cut('shop_t3.4.png',(100,576,800,936),'Card_Boost.png',navy)
cut('shop_t3.4.png',(100,930,800,1290),'Card_Power.png',navy)
cut('shop_t4.0.png',(100,616,800,976),'Card_Mega.png',navy)
cut('shop_t5.0.png',(100,458,800,826),'Card_Ultra.png',navy)
cut('shop_t5.0.png',(100,818,800,1180),'Card_Master.png',navy)
cut('shop_t7.9.png',(100,752,800,1345),'Coin_Grid.png',navy)
cut('pop_coinplus.png',(250,1260,650,1390),'Btn_More.png',dark)
cut('pop_noads.png',(100,135,815,1475),'Popup_AdFree.png',dark)
cut('pop_piggy.png',(90,170,830,1440),'Popup_InfinityBank.png',dark)
cut('now_state.png',(752,368,872,494),'Btn_NoAds.png',lambda c: (c[...,2]>180)&(c[...,0]<140))
