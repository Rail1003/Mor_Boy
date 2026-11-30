from pathlib import Path
from PIL import Image,ImageOps,ImageDraw
w=Path(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work')
for pat,name in [('Мусин_1.pdf-*.png','ref1-contact.png'),('Мусин_1-5.pdf-*.png','ref15-contact.png')]:
 paths=sorted(w.glob(pat),key=lambda p:int(p.stem.split('-')[-1])); thumbs=[]
 for p in paths:
  im=Image.open(p).convert('RGB');im.thumbnail((220,312));out=Image.new('RGB',(230,340),'#ccc');out.paste(im,((230-im.width)//2,15));ImageDraw.Draw(out).text((8,322),p.stem.split('-')[-1],fill='black');thumbs.append(out)
 sheet=Image.new('RGB',(230*5,340*((len(thumbs)+4)//5)),'white')
 for i,t in enumerate(thumbs):sheet.paste(t,((i%5)*230,(i//5)*340))
 sheet.save(w/name)
