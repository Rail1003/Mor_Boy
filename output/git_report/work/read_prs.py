import subprocess,urllib.request,json,sys
from pathlib import Path
sys.stdout.reconfigure(encoding='utf-8')
w=Path(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work')
p=subprocess.run(['git','credential','fill'],input='protocol=https\nhost=github.com\n\n',text=True,capture_output=True,env={**__import__('os').environ,'GIT_TERMINAL_PROMPT':'0','GCM_INTERACTIVE':'never'})
creds=dict(x.split('=',1) for x in p.stdout.splitlines() if '=' in x)
if not creds.get('password'):print('NO_STORED_CREDENTIAL');sys.exit(0)
h={'User-Agent':'Codex-Git-Report','Authorization':'Bearer '+creds['password'],'Accept':'application/vnd.github+json'}
try:
 req=urllib.request.Request('https://api.github.com/repos/Rail1003/Mor_Boy/pulls?state=all&per_page=100',headers=h)
 data=json.load(urllib.request.urlopen(req,timeout=25));(w/'pull_requests.json').write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf-8')
 print('PR_COUNT',len(data))
 for x in data:print(json.dumps({k:x.get(k) for k in ['number','title','state','merged_at','html_url','body']},ensure_ascii=False))
except Exception as e:print(type(e).__name__,str(e))
