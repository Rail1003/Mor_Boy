from docx import Document
from docx.shared import Cm, Pt
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from pathlib import Path
src=r'C:\Users\railm\Desktop\3 семак\отчеты\Мусин_1.docx'
out=r'C:\Users\railm\Desktop\Mor_boy\output\git_report\Мусин_отчёт_Git.docx'
d=Document(src)
body=d._element.body
for e in list(body):
 if e.tag != qn('w:sectPr'): body.remove(e)
s=d.sections[0];s.top_margin=Cm(2);s.bottom_margin=Cm(2);s.left_margin=Cm(3);s.right_margin=Cm(1)
s.different_first_page_header_footer=False
normal=d.styles['Normal'];normal.font.name='Times New Roman';normal.font.size=Pt(14)
normal.paragraph_format.line_spacing=1.5;normal.paragraph_format.space_after=Pt(0);normal.paragraph_format.first_line_indent=Cm(1.25);normal.paragraph_format.alignment=WD_ALIGN_PARAGRAPH.JUSTIFY
for name,size in [('Heading 1',18),('Heading 2',16)]:
 st=d.styles[name];st.font.name='Times New Roman';st.font.size=Pt(size);st.font.bold=True;st.font.color.rgb=__import__('docx').shared.RGBColor(0,0,0);st.paragraph_format.keep_with_next=True;st.paragraph_format.first_line_indent=Cm(0);st.paragraph_format.left_indent=Cm(1.25);st.paragraph_format.line_spacing=1.5
def p(t='',align=None):
 q=d.add_paragraph(t);q.alignment=align if align is not None else WD_ALIGN_PARAGRAPH.JUSTIFY;return q
def center(t):
 q=p(t,WD_ALIGN_PARAGRAPH.CENTER);q.paragraph_format.first_line_indent=Cm(0);return q
center('Институт кибербезопасности и цифровых технологий')
center('Кафедра КБ-9 «Предметно-ориентированные информационные системы»')
for _ in range(5):center('')
q=center('ОТЧЁТ ПО ПРАКТИЧЕСКОМУ ЗАДАНИЮ');q.runs[0].bold=True
center('по дисциплине «Разработка решений смешанной реальности»')
center('Тема: «Система контроля версий Git и работа с GitHub»')
for _ in range(5):center('')
for t in ['Выполнил:','Студент группы БСБО-41-25','Мусин Раиль Фанисович']:
 q=p(t,WD_ALIGN_PARAGRAPH.LEFT);q.paragraph_format.left_indent=Cm(8);q.paragraph_format.first_line_indent=Cm(0)
for _ in range(4):center('')
center('Москва, 2026 г.')
def h(t,l=1):
 q=d.add_paragraph(t,style='Heading '+str(l));q.paragraph_format.page_break_before=(l==1);return q
h('СОДЕРЖАНИЕ')
q=d.add_paragraph();field=OxmlElement('w:fldSimple');field.set(qn('w:instr'),'TOC \\o "1-2" \\h \\z \\u');q._p.append(field)
h('ВВЕДЕНИЕ');p('Цель работы — освоить основные приёмы контроля версий Git и взаимодействия с удалённым репозиторием GitHub на примере проекта Unity «Morskoy Boy». В работе рассматриваются подготовка проекта, создание веток, публикация изменений, проверка Pull Request и разрешение конфликта в сцене.')
h('1 ХОД ВЫПОЛНЕНИЯ РАБОТЫ')
sections=[
('1.1 Установить и подготовить консольную среду','На компьютере установлен Git версии 2.55.0.windows.5. В настройках репозитория указаны имя Rail1003 и почта автора коммитов. Проект расположен в каталоге C:\\Users\\railm\\Desktop\\Mor_boy. Для учебных изменений создана отдельная рабочая копия, чтобы сохранить незакоммиченные изменения исходного проекта.'),
('1.2 Создать локальный репозиторий и базовый каркас','Для работы использован ранее созданный репозиторий Mor_Boy. Начальный коммит 6b53d30 содержит файл .gitattributes. Файл .gitignore добавлен при включении проекта Unity в коммите a763bf4 и исключает временные каталоги Library, Temp, Logs и файлы сборки. Описание проекта README.md добавлено в первой учебной ветке и включено в основную ветку через первый Pull Request.'),
('1.3 Подготовить Unity-проект к хранению в Git','Проект Unity версии 6000.3.10f1 содержится в репозитории с коммита a763bf4. В настройках редактора указан текстовый режим сериализации сцен; для системы контроля версий установлен режим Visible Meta Files. Файлы .meta сохраняют идентификаторы и связи ресурсов Unity.'),
('1.4 Создать первую фича-ветку и выполнить изменение','От исходного состояния основной ветки создана ветка codex/git-practice-first. В сцене Assets/MorskoyBoy/Scenes/Battle.unity плотность тумана изменена с 0.01 на 0.012, также добавлен README.md с описанием проекта и проверкой. Изменения сохранены коммитом 2b6351b.'),
('1.5 Создать вторую фича-ветку для конфликта','От того же исходного состояния создана ветка codex/git-practice-alternative. В той же строке сцены плотность тумана изменена с 0.01 на 0.008. Изменение сохранено коммитом fc7f0dd. Различные значения в одной строке позволили получить конфликт после слияния первой ветки.'),
('1.6 Подготовить переход на GitHub','Использован существующий аккаунт Rail1003 и существующий репозиторий Mor_Boy. Удалённый адрес настроен по HTTPS: https://github.com/Rail1003/Mor_Boy.git. SSH-ключ в ходе данной работы не создавался и его подключение не подтверждено.'),
('1.7 Опубликовать локальную историю на GitHub','В удалённый репозиторий отправлены ветки codex/git-practice-first и codex/git-practice-alternative. Основная ветка main уже была опубликована. После отправки Git подтвердил создание обеих веток на сервере.'),
('1.8 Оформить Pull Request №1 и выполнить саморевью','Создан Pull Request №1: https://github.com/Rail1003/Mor_Boy/pull/1. В описании указаны цель, состав изменений и путь к сцене для проверки. При самопроверке оставлены три замечания о границах изменения, описании проекта и необходимости проверки сцены и консоли Unity. PR слит с созданием коммита слияния 65bd960.'),
('1.9 Оформить Pull Request №2 и задокументировать решение','Создан Pull Request №2: https://github.com/Rail1003/Mor_Boy/pull/2. При слиянии обновлённой main во вторую ветку Git обнаружил конфликт в Battle.unity: одна сторона содержала значение 0.008, другая — 0.012. Конфликтные маркеры удалены, восстановлено исходное значение 0.01 для сохранения прежней настройки сцены. Решение зафиксировано коммитом a196933, описание конфликта добавлено в PR. После отправки исправления PR слит коммитом 512edb1. Проверка сцены в Unity и скриншот итогового состояния ещё не выполнены.')]
for title,txt in sections:h(title,2);p(txt)
h('ЗАКЛЮЧЕНИЕ');p('В ходе работы использованы локальный и удалённый репозитории проекта Unity, созданы и опубликованы две ветки, оформлены и слиты два Pull Request. Практически выявлен и разрешён конфликт изменения одной строки сцены. Для полного завершения задания остаётся проверить сцену в Unity, приложить скриншот и настроить SSH-подключение.')
h('СПИСОК ИСПОЛЬЗОВАННЫХ ИСТОЧНИКОВ')
for t in ['1. Git. Документация Git [Электронный ресурс]. — Режим доступа: https://git-scm.com/docs.','2. GitHub Docs. Resolving a merge conflict using the command line [Электронный ресурс]. — Режим доступа: https://docs.github.com/en/pull-requests/how-tos/merge-and-close-pull-requests/resolving-a-merge-conflict-using-the-command-line.','3. Unity. Unity User Manual [Электронный ресурс]. — Режим доступа: https://docs.unity3d.com/Manual/.']:
 p(t)
settings=d.settings.element; upd=OxmlElement('w:updateFields');upd.set(qn('w:val'),'true');settings.append(upd)
for child in list(s.footer._element): s.footer._element.remove(child)
footer=s.footer.add_paragraph();footer.alignment=WD_ALIGN_PARAGRAPH.CENTER;footer.paragraph_format.first_line_indent=Cm(0)
pg=s._sectPr.find(qn('w:pgNumType'))
if pg is not None: s._sectPr.remove(pg)
pg=OxmlElement('w:pgNumType');pg.set(qn('w:start'),'1');s._sectPr.append(pg)
fld=OxmlElement('w:fldSimple');fld.set(qn('w:instr'),'PAGE');footer._p.append(fld)
d.save(out);print(out)
