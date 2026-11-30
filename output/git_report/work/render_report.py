import pypdfium2 as pdfium
from PIL import Image,ImageDraw
from pathlib import Path
w=Path(r'C:\Users\ra、本') if False else Path(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work')
d=pdfium.PdfDocument(w/'report.pdf'); print('PAGES',len(d));ims=[]
for i in range(len(d)):
 im=d[i].render(scale=1.1).to_pil();im.save(w/f'report-page-{i+1}.png');im.thumbnail((300,425));ims.append(im)
out=Image.new('RGB',(300*4,450*((len(ims)+3)//4)),'white')
for i,im in enumerate(ims):out.paste(im,((i%4)*300,(i//4)*450));ImageDraw.Draw(out).text(((i%4)*300,(i//4)*450+426),str(i+1),fill='black')
out.save(w/'report-contact.png')
