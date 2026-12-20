# Erzeugt das Programmsymbol (assets/app.ico in 9 Größen, assets/icon.png 256 px):
# silberne Verlaufskachel mit schwarzer "AV"-Ligatur (A und V teilen sich einen Schenkel).
# Nur Python-Standardbibliothek. Aufruf: python tools/make_app_icon.py
import math, zlib, struct, sys
def seg(px,py,ax,ay,bx,by):
    dx,dy=bx-ax,by-ay; t=max(0,min(1,((px-ax)*dx+(py-ay)*dy)/(dx*dx+dy*dy)))
    return math.hypot(px-ax-t*dx,py-ay-t*dy)
def rbox(px,py,x0,y0,x1,y1,r):
    cx,cy=(x0+x1)/2,(y0+y1)/2; hx,hy=(x1-x0)/2-r,(y1-y0)/2-r
    qx,qy=abs(px-cx)-hx,abs(py-cy)-hy
    return math.hypot(max(qx,0),max(qy,0))+min(max(qx,qy),0)-r
TOP=(236,237,240); BOT=(184,187,194)   # Silber, oben heller
INK=(28,28,30)                          # Ligatur fast schwarz
EDGE=(140,143,150)                      # feiner Rand, damit die Kachel auf Weiß nicht verschwimmt
# AV-Ligatur (Variante B, 16er-Einheiten) in die Kachel einpassen
B=[((1.8,13.3),(5.75,2.7),1.9),((5.75,2.7),(10.25,13.3),1.9),((10.25,13.3),(14.2,2.7),1.9),((3.6,9.6),(7.5,9.6),1.6)]
def lines_for(size):
    # kleine Größen: Ligatur größer und kräftiger, damit sie lesbar bleibt
    s=0.80 if size<=16 else 0.75 if size<=24 else 0.70 if size<=32 else 0.66
    wf=1.15 if size<=24 else 1.05
    ox=8-8*s; oy=8-8*s
    return [((a[0]*s+ox,a[1]*s+oy),(b[0]*s+ox,b[1]*s+oy),w*s*wf) for a,b,w in B]
def margin(size):
    # Rand um die Kachel (16er-Einheiten): große Symbole mit Luft wie übliche Windows-Programmsymbole,
    # kleine knapp, damit "AV" lesbar bleibt
    return 0.6 if size<=24 else 1.0 if size<=48 else 1.4
def render(size):
    N=8 if size<=48 else 3
    k=16/size; img=[]; M=margin(size); sc=(16-2*M)/(16-1.2); R=3.6*sc
    LINES=[((8+(a[0]-8)*sc,8+(a[1]-8)*sc),(8+(b[0]-8)*sc,8+(b[1]-8)*sc),w*sc) for a,b,w in lines_for(size)]
    for py in range(size):
        row=[]
        for px in range(size):
            tile=0; glyph=0; edge=0
            ew=max(k*1.0, 0.06)   # Randbreite: 1 Bildpixel
            for sy in range(N):
                for sx in range(N):
                    x=(px+(sx+.5)/N)*k; y=(py+(sy+.5)/N)*k
                    d=rbox(x,y,M,M,16-M,16-M,R)
                    if d<=0:
                        tile+=1
                        if any(seg(x,y,a[0],a[1],b[0],b[1])<=w/2 for a,b,w in LINES): glyph+=1
                        elif d>-ew: edge+=1
            n=N*N; t=(py+.5)/size
            base=tuple(TOP[i]+(BOT[i]-TOP[i])*t for i in range(3))
            if tile==0: row.append((0,0,0,0)); continue
            g=glyph/tile; e=edge/tile
            col=tuple(round(base[i]*(1-g-e)+INK[i]*g+EDGE[i]*e) for i in range(3))
            row.append(col+(round(255*tile/n),))
        img.append(row)
    return img
def png(img):
    h=len(img); w=len(img[0])
    raw=b''.join(b'\x00'+bytes(v for p in r for v in p) for r in img)
    ch=lambda t,d: struct.pack('>I',len(d))+t+d+struct.pack('>I',zlib.crc32(t+d)&0xffffffff)
    return b'\x89PNG\r\n\x1a\n'+ch(b'IHDR',struct.pack('>IIBBBBB',w,h,8,6,0,0,0))+ch(b'IDAT',zlib.compress(raw,9))+ch(b'IEND',b'')
sizes=[16,20,24,32,40,48,64,128,256]
pngs=[png(render(sz)) for sz in sizes]
out=struct.pack('<HHH',0,1,len(sizes)); off=6+16*len(sizes); body=b''
for sz,p in zip(sizes,pngs):
    out+=struct.pack('<BBBBHHII',sz%256,sz%256,0,0,1,32,len(p),off+len(body)); body+=p
import os
here=os.path.dirname(os.path.abspath(__file__))
assets=os.path.join(here,'..','assets')
open(os.path.join(assets,'app.ico'),'wb').write(out+body)
open(os.path.join(assets,'icon.png'),'wb').write(pngs[-1])
print('assets/app.ico und assets/icon.png geschrieben')
