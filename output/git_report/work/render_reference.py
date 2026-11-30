import sys,pypdfium2 as pdfium
from pathlib import Path
sys.stdout.reconfigure(encoding='utf-8')
b=Path(r'C:\Users\railm\Desktop\3 семак\отчеты');w=Path(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work')
for n in ['Мусин_1.pdf','Мусин_1-5.pdf']:
 d=pdfium.PdfDocument(b/n);print(n,len(d))
 for i in range(len(d)):d[i].render(scale=0.8).to_pil().save(w/(n+f'-{i+1}.png'))
