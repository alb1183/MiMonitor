import re, sys, markdown
src, out = sys.argv[1], sys.argv[2]
md = open(src, encoding='utf-8').read()
# GitHub alerts: > [!NOTE] ...
def alert(m):
    body = re.sub(r'^> ?', '', m.group(2), flags=re.M)
    inner = markdown.markdown(body)
    return f'<div class="alert"><p class="alert-title">ⓘ Note</p>{inner}</div>\n'
md = re.sub(r'^> \[!(NOTE)\]\n((?:>.*\n?)+)', alert, md, flags=re.M)
md = md.replace('src="MiMonitor/docs/img/', 'src="img/')
# markdown inside <details>: render it with md_in_html
md = md.replace('<details>', '<details markdown="1">').replace('<div align="center">', '<div align="center" markdown="1">')
html = markdown.markdown(md, extensions=['tables', 'fenced_code', 'md_in_html', 'toc'])
html = html.replace('href="LICENSE"', 'href="../../LICENSE"').replace('href="README.upstream.md"', 'href="../../README.upstream.md"').replace('href="MiMonitor"', 'href=".."')
css = """
body{background:#0d1117;color:#e6edf3;font:16px/1.5 -apple-system,BlinkMacSystemFont,"Segoe UI","Noto Sans",Helvetica,Arial,sans-serif;margin:0}
.bar{background:#010409;border-bottom:1px solid #30363d;padding:14px 24px;font-size:14px;color:#9198a1}
.bar b{color:#e6edf3}
.box{max-width:1012px;margin:24px auto;border:1px solid #30363d;border-radius:6px}
.box-head{padding:10px 16px;border-bottom:1px solid #30363d;font-size:14px;font-weight:600}
article{padding:32px 32px 40px}
h1,h2{border-bottom:1px solid #3d444db3;padding-bottom:.3em}
h1{font-size:2em;margin:.67em 0}h2{font-size:1.5em;margin-top:24px}h3{font-size:1.25em}
a{color:#4493f8;text-decoration:none}a:hover{text-decoration:underline}
code{background:#656c7633;padding:.2em .4em;border-radius:6px;font:85% ui-monospace,SFMono-Regular,Consolas,monospace}
pre{background:#151b23;padding:16px;border-radius:6px;overflow:auto}pre code{background:none;padding:0;font-size:85%}
table{border-collapse:collapse;margin:16px 0;display:block;overflow:auto}
th,td{border:1px solid #3d444d;padding:6px 13px}tr:nth-child(2n){background:#151b23}
img{max-width:100%;box-sizing:content-box}
hr{border:0;height:.25em;background:#3d444d;margin:24px 0}
details{margin:16px 0}summary{cursor:pointer}
.alert{border-left:.25em solid #4493f8;padding:8px 16px;margin:16px 0}.alert-title{color:#4493f8;font-weight:500;margin:0 0 4px}
.alert p{margin:4px 0}
sub{color:#9198a1}
"""
open(out, 'w', encoding='utf-8').write(f'''<!DOCTYPE html>
<html lang="es"><head><meta charset="utf-8"><title>MiMonitor — README</title><style>{css}</style></head>
<body><div class="bar">Vista previa · así se verá en <b>GitHub</b> (tema oscuro)</div>
<div class="box"><div class="box-head">📖 README.md</div><article>
{html}
</article></div></body></html>''')
