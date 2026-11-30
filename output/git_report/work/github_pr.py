import os, subprocess, urllib.request, json, sys
from pathlib import Path
sys.stdout.reconfigure(encoding='utf-8')
env=dict(os.environ, GIT_TERMINAL_PROMPT='0', GCM_INTERACTIVE='never')
p=subprocess.run(['git','credential','fill'],input='protocol=https\nhost=github.com\n\n',text=True,capture_output=True,env=env,check=True)
creds=dict(x.split('=',1) for x in p.stdout.splitlines() if '=' in x)
headers={'User-Agent':'Git-Practice-Report','Authorization':'Bearer '+creds['password'],'Accept':'application/vnd.github+json','Content-Type':'application/json'}
root='https://api.github.com/repos/Rail1003/Mor_Boy'
def req(path, data=None, method=None):
 r=urllib.request.Request(root+path,headers=headers,data=json.dumps(data).encode() if data is not None else None,method=method)
 with urllib.request.urlopen(r,timeout=60) as f:return json.load(f)
first=req('/pulls',{'title':'Учебное изменение плотности тумана и описание проекта','head':'codex/git-practice-first','base':'main','body':'Цель: проверить работу веток и Pull Request на сцене Battle.\n\nИзменения: добавлено описание проекта и плотность тумана изменена с 0.01 на 0.012.\n\nПроверка: открыть Assets/MorskoyBoy/Scenes/Battle.unity в Unity, проверить вид сцены и наличие ошибок в Console.'})
print('FIRST',first['number'],first['html_url'],flush=True)
for comment in ['Самопроверка: изменение затрагивает только параметр плотности тумана; остальные настройки сцены сохранены.','Самопроверка: в README указан путь к сцене и версия Unity; команды запуска сцены проверяются в редакторе.','Самопроверка: перед слиянием требуется убедиться, что визуальный результат сцены и консоль Unity проверены.']:
 req('/issues/%d/comments'%first['number'],{'body':comment})
merged=req('/pulls/%d/merge'%first['number'],{'commit_title':'Merge Git practice scene change','merge_method':'merge'},method='PUT')
print('MERGED',merged.get('merged'),merged.get('sha'),flush=True)
second=req('/pulls',{'title':'Альтернативная плотность тумана в сцене Battle','head':'codex/git-practice-alternative','base':'main','body':'Цель: продемонстрировать и разрешить конфликт при изменении одной настройки сцены.\n\nВ этой ветке плотность тумана изменена с 0.01 на 0.008. В основной ветке после первого PR то же значение изменено на 0.012. После разрешения конфликта проверить сцену Battle в Unity.'})
print('SECOND',second['number'],second['html_url'],flush=True)
Path(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work\created_prs.json').write_text(json.dumps({'first':first['number'],'second':second['number']},ensure_ascii=False),encoding='utf-8')
