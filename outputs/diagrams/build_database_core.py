import xml.etree.ElementTree as E
from pathlib import Path
import html

out=Path('outputs/diagrams')
mx=E.Element('mxfile', host='app.diagrams.net', type='device')
d=E.SubElement(mx, 'diagram', id='database-core', name='Структура БД')
m=E.SubElement(d, 'mxGraphModel', dx='1600', dy='1700', grid='1', gridSize='10', guides='1', tooltips='1', connect='1',
    arrows='1', fold='1', page='1', pageScale='1', pageWidth='1654', pageHeight='2000', math='0', shadow='0')
r=E.SubElement(m, 'root'); E.SubElement(r, 'mxCell', id='0'); E.SubElement(r, 'mxCell', id='1', parent='0')
boxes={}
def table(name, x, y, fields, aux=False, notes=''):
    rows=[]
    for key,field,typ in fields:
        rows.append(
            '<tr><td style="padding:3px 6px;width:45px"><b>'+key+'</b></td><td style="padding:3px 4px">'+html.escape(
                field)+'</td><td style="padding:3px 6px;color:#555">'+html.escape(typ)+'</td></tr>')
    body='<table style="width:100%;border-collapse:collapse;font-size:12px">'+''.join(rows)+'</table>'
    if notes: body+='<div style="padding:6px;font-size:11px">'+html.escape(notes)+'</div>'
    height=40+25*len(fields)+(40 if notes else 0)
    c=E.SubElement(r, 'mxCell', id=name, value=name+(' (скорочено)' if aux else ''),
        style='swimlane;html=1;startSize=32;horizontal=1;rounded=0;collapsible=0;fontStyle=1;fontSize=14;fillColor='+('#eeeeee' if aux else '#dae8fc')+';strokeColor=#444444;align=center;',
        vertex='1', parent='1')
    E.SubElement(c, 'mxGeometry', x=str(x), y=str(y), width='460', height=str(height), attrib={'as':'geometry'})
    c=E.SubElement(r, 'mxCell', id=name+'_fields', value=body,
        style='text;html=1;align=left;verticalAlign=top;whiteSpace=wrap;overflow=fill;spacing=0;strokeColor=none;fillColor=none;',
        vertex='1', parent=name)
    E.SubElement(c, 'mxGeometry', x='0', y='32', width='460', height=str(height-32), attrib={'as':'geometry'})
    boxes[name]=height

def fs(s):
    return [tuple(v.split('|')) for v in s.split(';')]

table('experiments', 30, 70, fs(
    'PK|id|uuid;|title|varchar(200);|description|varchar(4000)?;|status|smallint;|gaze_tracking_policy|smallint;|post_task_assessment_policy|smallint;|created_at|timestamptz;|published_at|timestamptz?;|closed_at|timestamptz?'))
table('experiment_interfaces', 30, 400, fs(
    'PK|id|uuid;FK|experiment_id|uuid;|name|varchar(200);|delivery_mode|smallint;|start_url|varchar(2048)?;|hosted_template_key|varchar(100)?;|allowed_origin|varchar(2048)?;|version_label|varchar(100);|tracking_enabled|boolean;|default_presentation_order|integer'))
table('experiment_tasks', 30, 790, fs(
    'PK|id|uuid;FK|experiment_interface_id|uuid;|title|varchar(200);|instructions|varchar(8000);|default_presentation_order|integer;|completion_rule_type|smallint;|completion_rule_json|jsonb;|significant_actions_json|jsonb;|error_definitions_json|jsonb;|reference_meaningful_action_count|integer?;|reference_mouse_path_length|double precision?;|reference_state_route_json|jsonb;|expected_result_json|jsonb;|inactivity_threshold_ms|integer'))
table('experiment_access_links', 570, 70, fs('PK|id|uuid;FK|experiment_id|uuid'), True)
table('participants', 1110, 70, fs('PK|id|uuid'), True)
table('sessions', 570, 260, fs('PK|id|uuid;FK|experiment_access_link_id|uuid;FK, UQ|participant_id|uuid'), True)
table('session_interface_executions', 570, 490, fs('PK|id|uuid;FK|session_id|uuid;FK|experiment_interface_id|uuid'),
    True, 'AK (id, session_id)')
table('session_task_executions', 570, 790, fs(
    'PK|id|uuid;FK|session_interface_execution_id|uuid;FK|experiment_task_id|uuid;|status|smallint;|presentation_order|integer;|started_at|timestamptz?;|finished_at|timestamptz?;|result_validity|smallint?;|final_state_json|jsonb?'))
table('telemetry_streams', 1110, 260, fs('PK|id|uuid;FK*|session_interface_execution_id|uuid;FK*|session_id|uuid;AK*|producer_type|smallint'), True,
    'AK (id, producer_type); AK (id, session_id, producer_type)')
table('telemetry_clock_epochs', 1110, 550, fs('PK|id|uuid;FK|telemetry_stream_id|uuid'), True,
    'AK (id, telemetry_stream_id)')
table('browser_telemetry_events', 1110, 790, fs(
    'PK|id|uuid;FK*|telemetry_stream_id|uuid;FK*|producer_type|smallint;FK*|clock_epoch_id|uuid;FK|session_task_execution_id|uuid?;|sequence_number|bigint;|event_type|varchar(40);|client_wall_clock_at|timestamptz;|client_monotonic_microseconds|bigint;|server_received_at|timestamptz;|payload|jsonb'),
    False, 'UQ (telemetry_stream_id, sequence_number)')
table('task_metric_results', 30, 1300, fs(
    'PK|id|uuid;FK|session_task_execution_id|uuid;|algorithm_version|varchar(40);|calculated_at|timestamptz;|task_completion_time_ms|double precision?;|weighted_error_rate|double precision?;|interaction_overhead|double precision?;|inactivity_ratio|double precision?;|relative_mouse_path_length|double precision?;|revisit_rate|double precision?;|quadrant_gaze_dwell_mean_ms|double precision?;|task_success|boolean;|quality_flags|bigint;|inputs_json|jsonb'),
    False, 'UQ (session_task_execution_id, algorithm_version)')
table('post_task_workload_assessments', 570, 1300, fs(
    'PK|id|uuid;FK|session_task_execution_id|uuid;|assessment_type|varchar(40);|assessment_version|varchar(40);|mental_demand|integer;|physical_demand|integer;|temporal_demand|integer;|performance|integer;|effort|integer;|frustration|integer;|raw_score|double precision;|completed_at|timestamptz'),
    False, 'UQ (session_task_execution_id, assessment_type)')

def edge(a, b, label='', optional=False, one=False, style=''):
    end='ERzeroToOne' if one else 'ERzeroToMany'
    c=E.SubElement(r, 'mxCell', id='e'+str(len(r)), value=label,
        style='edgeStyle=orthogonalEdgeStyle;rounded=0;html=1;startArrow='+('ERzeroToOne' if optional else 'ERone')+';startFill=0;endArrow='+end+';endFill=0;strokeWidth=1.3;fontSize=11;labelBackgroundColor=#ffffff;'+style,
        edge='1', parent='1', source=a, target=b)
    E.SubElement(c, 'mxGeometry', relative='1', attrib={'as':'geometry'})
edge('experiments', 'experiment_interfaces', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('experiments', 'experiment_access_links', style='exitX=1;exitY=0.15;entryX=0;entryY=0.5;')
edge('experiment_access_links', 'sessions', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('participants', 'sessions', one=True, style='exitX=0;exitY=0.5;entryX=1;entryY=0.2;')
edge('sessions', 'session_interface_executions', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('experiment_interfaces', 'session_interface_executions', style='exitX=1;exitY=0.4;entryX=0;entryY=0.4;')
edge('experiment_interfaces', 'experiment_tasks', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('session_interface_executions', 'session_task_executions', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('experiment_tasks', 'session_task_executions', style='exitX=1;exitY=0.15;entryX=0;entryY=0.2;')
edge('session_interface_executions', 'telemetry_streams', '(id, session_id)',
    style='exitX=1;exitY=0.2;entryX=0;entryY=0.8;')
edge('telemetry_streams', 'telemetry_clock_epochs', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('telemetry_clock_epochs', 'browser_telemetry_events', '(id, telemetry_stream_id)',
    style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
edge('telemetry_streams', 'browser_telemetry_events', '(id, producer_type)',
    style='exitX=1;exitY=0.6;entryX=1;entryY=0.15;')
edge('session_task_executions', 'browser_telemetry_events', optional=True,
    style='exitX=1;exitY=0.4;entryX=0;entryY=0.4;')
edge('session_task_executions', 'task_metric_results', style='exitX=0;exitY=0.8;entryX=1;entryY=0.12;')
edge('session_task_executions', 'post_task_workload_assessments', style='exitX=0.5;exitY=1;entryX=0.5;entryY=0;')
legend='Фрагмент структури БД CognitiveLoad<br><br>Сині таблиці — основні поля; сірі — допоміжні таблиці, лише ключі.<br>PK — первинний ключ; FK — зовнішній ключ; AK — альтернативний ключ; UQ — унікальність.<br>FK* — компонент складеного зовнішнього ключа.<br>? — допускається NULL.<br>Зв’язки позначені нотацією «вороняча лапка». Біля батьківської таблиці — 1 (або 0..1 для nullable FK), біля дочірньої — 0..N.<br><br>Показано фрагмент фізичної схеми. Інші поля, таблиці та обмеження опущено. Інтегральний показник обчислюється під час підготовки результатів.'
c=E.SubElement(r, 'mxCell', id='legend', value=legend,
    style='text;html=1;whiteSpace=wrap;align=left;verticalAlign=top;fontSize=14;spacing=12;', vertex='1', parent='1')
E.SubElement(c, 'mxGeometry', x='1110', y='1320', width='460', height='380', attrib={'as':'geometry'})
path=out/'database-core.drawio'
E.ElementTree(mx).write(path, encoding='utf-8', xml_declaration=True)
# Plain model is also accepted by Extras / Edit Diagram.
E.ElementTree(m).write(out/'database-core.xml', encoding='utf-8', xml_declaration=True)
check=E.parse(path)
ids={c.attrib['id'] for c in check.findall('.//mxCell')}
for e in check.findall('.//mxCell[@edge="1"]'):
    assert e.attrib['source'] in ids and e.attrib['target'] in ids
print(f'{path.resolve()}\n13 tables, 16 relationships; XML and all edge references verified')
