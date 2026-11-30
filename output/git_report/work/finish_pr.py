exec(open(r'C:\Users\railm\Desktop\Mor_boy\output\git_report\work\github_pr.py',encoding='utf-8').read().split('first=req(')[0])
body='Цель: продемонстрировать разрешение конфликта в сцене Battle.\n\nПричина конфликта: обе ветки изменили одну строку m_FogDensity в Assets/MorskoyBoy/Scenes/Battle.unity: первый PR установил 0.012, второй — 0.008.\n\nРешение: конфликт разрешён вручную, маркеры удалены, восстановлено исходное значение 0.01, чтобы сохранить прежний вид сцены. Изменение зафиксировано коммитом a196933.\n\nПроверка в Unity и скриншот сцены выполняются отдельно.'
req('/pulls/2',{'body':body},method='PATCH')
r=req('/pulls/2/merge',{'commit_title':'Merge Git practice conflict resolution','merge_method':'merge'},method='PUT')
print('MERGED',r.get('merged'),r.get('sha'))
