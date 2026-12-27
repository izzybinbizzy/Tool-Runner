# Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
# symbols.py <out.ttf> : the few symbols WPF's Fluent theme takes from "Segoe Fluent Icons", and the marks the window itself writes, drawn anew as
# plain strokes and shapes
import sys,math
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
U=1000
def poly(pen,pts):
    a=sum(x1*y2-x2*y1 for (x1,y1),(x2,y2) in zip(pts,pts[1:]+pts[:1]))
    pts=pts if a<0 else pts[::-1]          # filled shapes run clockwise
    pen.moveTo(pts[0]); [pen.lineTo(p) for p in pts[1:]]; pen.closePath()
def stroke(pen,pts,w=70):
    for (x1,y1),(x2,y2) in zip(pts,pts[1:]):
        d=math.hypot(x2-x1,y2-y1); ux,uy=(x2-x1)/d*w/2,(y2-y1)/d*w/2
        poly(pen,[(round(x),round(y)) for x,y in ((x1-ux-uy,y1-uy+ux),(x2+ux-uy,y2+uy+ux),(x2+ux+uy,y2+uy-ux),(x1-ux+uy,y1-uy-ux))])
def disc(pen,cx,cy,r): poly(pen,[(round(cx+r*math.cos(t*math.pi/16)),round(cy+r*math.sin(t*math.pi/16))) for t in range(32)])
turn=lambda pts,k:[((x,y),(1000-x,1000-y),(1000-y,x),(y,1000-x))[k] for x,y in pts]   # 0 as is, 1 upside down, 2 and 3 a quarter
chev=[(200,640),(500,340),(800,640)]; tri=[(200,650),(800,650),(500,330)]
D={0xE70D:lambda p:stroke(p,chev),0xE70E:lambda p:stroke(p,turn(chev,1)),0xE76C:lambda p:stroke(p,turn(chev,2)),0xE76B:lambda p:stroke(p,turn(chev,3)),
 0xEDDC:lambda p:poly(p,tri),0xEDDB:lambda p:poly(p,turn(tri,1)),0xEDDA:lambda p:poly(p,turn(tri,2)),0xEDD9:lambda p:poly(p,turn(tri,3)),
 0xF090:lambda p:poly(p,tri),0xF08E:lambda p:poly(p,turn(tri,2)),0xE73E:lambda p:stroke(p,[(150,500),(400,250),(860,730)],80),
 0xE9AE:lambda p:stroke(p,[(220,500),(780,500)],90),0xE915:lambda p:disc(p,500,500,220),0xE894:lambda p:(stroke(p,[(220,220),(780,780)]),stroke(p,[(220,780),(780,220)])),
 0xE72B:lambda p:(stroke(p,[(180,500),(850,500)]),stroke(p,[(450,800),(160,500),(450,200)])),0xE72A:lambda p:(stroke(p,[(150,500),(820,500)]),stroke(p,[(550,800),(840,500),(550,200)])),
 0xE787:lambda p:(stroke(p,[(130,130),(870,130),(870,850),(130,850),(130,130)],60),stroke(p,[(130,650),(870,650)],60),stroke(p,[(330,790),(330,960)],60),stroke(p,[(670,790),(670,960)],60)),
 0x2714:lambda p:stroke(p,[(120,430),(380,170),(880,700)],130),0x2716:lambda p:(stroke(p,[(200,150),(800,750)],140),stroke(p,[(200,750),(800,150)],140)),
 0x25CF:lambda p:disc(p,500,400,260),0x25A0:lambda p:poly(p,[(220,120),(780,120),(780,680),(220,680)]),0x25B6:lambda p:poly(p,[(240,80),(240,720),(800,400)]),
 0xF169:lambda p:[disc(p,x,y,60) for x,y in ((800,200),(550,200),(300,200),(800,450),(550,450),(800,700))]}
order=['.notdef','space']+['u%04X'%c for c in D]; G={}
for n in order:
    pen=TTGlyphPen(None)
    if n[0]=='u': D[int(n[1:],16)](pen)
    G[n]=pen.glyph()
fb=FontBuilder(U,isTTF=True); fb.setupGlyphOrder(order); fb.setupCharacterMap({32:'space',**{c:'u%04X'%c for c in D}}); fb.setupGlyf(G)
fb.setupHorizontalMetrics({n:(U,0) for n in order}); fb.setupHorizontalHeader(ascent=1000,descent=0)
fb.setupNameTable({'familyName':'Tool Runner Symbols','styleName':'Regular','uniqueFontIdentifier':'Tool Runner Symbols 1','fullName':'Tool Runner Symbols','psName':'ToolRunnerSymbols-Regular','version':'Version 1.0'})
fb.setupOS2(sTypoAscender=1000,sTypoDescender=0,usWinAscent=1000,usWinDescent=0,fsSelection=0x40); fb.setupPost(); fb.save(sys.argv[1])
