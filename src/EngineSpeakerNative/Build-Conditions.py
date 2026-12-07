"""Generate small speaker-only mute-condition metadata from local typed Init dump."""
from pathlib import Path
import xml.etree.ElementTree as E,re,json
root=Path(__file__).resolve().parents[2]
r=E.fromstring('<banks>'+re.sub(r'<\?xml[^>]*>','',(root/'work/platform-analysis/pc-haptics-parsed.xml').read_text())+'</banks>')
nodes={int(o.find("field[@name='ulID']").get('value')):o for o in r.iter('object') if o.get('name')=='CAkBus'}
targets={1334442663}
while True:
 more=targets|{i for i,o in nodes.items() if int(o.find(".//field[@name='OverrideBusId']").get('value')) in targets}
 if more==targets:break
 targets=more
mutes=[];rtpcs=set();defaults={}
for o in r.iter('object'):
 if o.get('name')=='RTPCRamping':
  i=o.find("field[@name='RTPC_ID']");v=o.find("field[@name='fValue']")
  if i is not None and v is not None:defaults[int(i.get('value'))]=float(v.get('value'))
for bus in sorted(targets):
 for o in nodes[bus].iter('object'):
  if o.get('name')=='RTPC':rtpcs.add(int(o.find("field[@name='RTPCID']").get('value')))
  if o.get('name')=='AkStateGroupChunk':
   group=int(o.find("field[@name='ulStateGroupID']").get('value'))
   for s in o.iter('object'):
    if s.get('name')!='AkState':continue
    for q in s.iter('object'):
     pid=q.find("field[@name='pID']");v=q.find("field[@name='pValue']")
     if pid is not None and v is not None and pid.get('value')=='0' and float(v.get('value'))<=-96:
      mutes.append((bus,group,int(s.find("field[@name='ulStateID']").get('value'))))
text='#pragma once\n#include <cstdint>\nstruct SpeakerMuteCondition {uint32_t bus,group,state;};\ninline constexpr SpeakerMuteCondition SpeakerMutes[]={'+','.join('{%su,%su,%su}'%x for x in mutes)+'};\n'
text+='inline constexpr uint32_t SpeakerStateGroups[]={'+','.join(str(i)+'u' for i in sorted({x[1] for x in mutes}))+'};\n'
text+='inline constexpr uint32_t SpeakerRtpcs[]={'+','.join(str(i)+'u' for i in sorted(rtpcs))+'};\n'
(root/'work/engine-speaker/SpeakerConditions.h').write_text(text)
(root/'work/speaker-analysis/engine-speaker-conditions.json').write_text(json.dumps({'buses':sorted(targets),'mute_conditions':mutes,'rtpc_defaults':{str(i):defaults[i] for i in sorted(rtpcs)},'source':'work/platform-analysis/pc-haptics-parsed.xml','mode':'read-only; no state or RTPC overrides'},indent=2))
print('Generated',len(mutes),'mute conditions;',len(set(x[1] for x in mutes)),'state queries;',len(rtpcs),'RTPC queries')
