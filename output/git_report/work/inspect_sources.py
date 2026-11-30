import sys, json, zipfile
from pathlib import Path
from docx import Document
from pypdf import PdfReader
sys.stdout.reconfigure(encoding='utf-8')
base=Path(r'C:\Users\railm\Desktop\3 семак\отчеты')
for p in [Path(r'C:\Users\railm\Downloads\Практическое задание - Git.pdf'),base/'Требования к оформлению отчёта.pdf']:
 print('\nFILE',p)
 for i,page in enumerate(PdfReader(p).pages): print('PAGE',i+1, page.extract_text())
for name in ['Мусин_1.docx','Мусин_1-5.docx']:
 d=Document(base/name)
 print('\nFILE', name)
 for i,p in enumerate(d.paragraphs):
  if p.text: print(i,p.style.name,repr(p.text))
 for i,s in enumerate(d.sections):
  print('SECTION',i, 'size',s.page_width.cm,s.page_height.cm,'margins',s.top_margin.cm,s.bottom_margin.cm,s.left_margin.cm,s.right_margin.cm,'different_first',s.different_first_page_header_footer)
 print('TABLES', [[ [c.text for c in r.cells] for r in t.rows] for t in d.tables])
