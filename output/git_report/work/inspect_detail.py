import sys,json,hashlib,zipfile
from pathlib import Path
from docx import Document
from pypdf import PdfReader
from lxml import etree
sys.stdout.reconfigure(encoding='utf-8')
b=Path(r'C:\Users\railm\Desktop\3 семак\отчеты'); w=Path(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work')
pdf=PdfReader(b/'Требования к оформлению отчёта.pdf')
(w/'requirements.txt').write_text('\n'.join('PAGE '+str(i+1)+'\n'+p.extract_text() for i,p in enumerate(pdf.pages)),encoding='utf-8')
print('REQUIREMENTS PAGES',len(pdf.pages))
for n in ['Мусин_1.docx','Мусин_1-5.docx']:
 d=Document(b/n); print('\n',n,'paras',len(d.paragraphs),'inline shapes',len(d.inline_shapes))
 for i,p in enumerate(d.paragraphs):
  if i<60 or (p.style.name not in ['Normal','Осн текст','List Paragraph'] and i<100):
   print(i,p.style.name,repr(p.text), 'align',p.alignment,'left',p.paragraph_format.left_indent,'first',p.paragraph_format.first_line_indent)
   if i<26: print('RUNS',[(r.text,r.font.name,r.font.size.pt if r.font.size else None,r.bold) for r in p.runs if r.text])
 for st in ['Normal','Title','Heading 1','Heading 2','Осн текст','ЗАГ 1 УР','ЗАГ 2 УР']:
  if st in d.styles:
   s=d.styles[st];print('STYLE',st,s.element.xml)
 with zipfile.ZipFile(b/n) as z:
  (w/(n+'.inventory.json')).write_text(json.dumps({a:hashlib.sha256(z.read(a)).hexdigest() for a in z.namelist()},ensure_ascii=False,indent=2),encoding='utf-8')
 print('HASH',hashlib.sha256((b/n).read_bytes()).hexdigest())
