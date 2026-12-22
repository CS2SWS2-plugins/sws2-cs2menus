#!/usr/bin/env python3
"""Generate a standalone browser approximation of the native Panorama menu.

The preview uses sample data. Validate native rendering/input in CS2 separately.
"""
from pathlib import Path
import html
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
LAYOUT = ROOT / 'workshop/panorama/layout/custom_game/sws2cs2menus/menu.xml'
STYLE = ROOT / 'workshop/panorama/styles/custom_game/sws2cs2menus/menu.css'


def element(node):
    tag = {'Panel': 'div', 'Label': 'span', 'Button': 'button'}[node.tag]
    attrs = ''.join(f' {key}="{html.escape(node.attrib[key], quote=True)}"'
                    for key in ('id', 'class') if key in node.attrib)
    value = node.get('text', '')
    if value.startswith('{s:'):
        value = ''
    return f'<{tag}{attrs}>{html.escape(value)}'+''.join(element(c) for c in node)+f'</{tag}>'


css = STYLE.read_text()
css += '\n' + (STYLE.parent / 'map_thumbnails.css').read_text()
css += '\n' + (STYLE.parent / 'workshop_previews_v3.css').read_text()
css = css.replace('file://{images}/', '../workshop/panorama/images/')
css = css.replace('flow-children: down;', 'display: flex; flex-direction: column;')
css = css.replace('flow-children: right;', 'display: flex; flex-direction: row;')
css = css.replace('width: fill-parent-flow(1);', 'flex: 1; min-width: 0; width: auto;')
css = css.replace('height: fill-parent-flow(1);', 'flex: 1; min-height: 0; height: auto;')
css = css.replace('height: fit-children;', 'height: auto; flex: none;')
css = css.replace('visibility: collapse;', 'display: none !important;')
css = css.replace('visibility: visible;', 'display: flex !important;')
css = css.replace('Label', 'span')
css = re.sub(r'box-shadow: fill (#[0-9a-f]+) ([^;]+);', r'box-shadow: \2 \1;', css)
css = re.sub(r'(horizontal|vertical)-align: [\w-]+;', '', css)
css = '\n'.join(line.rstrip() for line in css.split('\n'))
css = re.sub(r"@keyframes '([^']+)'", r'@keyframes \1', css)
body = element(ET.parse(LAYOUT).getroot().find('Panel'))
adapter = '''
* { box-sizing: border-box; flex-shrink: 0; }
body { margin: 0; overflow: hidden; font: 14px "Noto Sans CJK SC", "Microsoft YaHei", sans-serif; background: #151b20; color: #e4e8eb; }
button { position: relative; font: inherit; cursor: pointer; color: inherit; text-align: left; border: 0; background: transparent; }
button:focus-visible { outline: 1px solid #98c8bc; outline-offset: 2px; }
span { display: block; }
div { position: relative; }
button:disabled { cursor: default; }
#stage { width: 1920px; height: 1080px; position: absolute; transform-origin: top left; }
.game { position: absolute; inset: 0; overflow: hidden; background: radial-gradient(ellipse at 60% 35%, #39454c, #252f38 45%, #131c22 85%); }
.game:before { content: ''; position: absolute; inset: 0; background: repeating-linear-gradient(0deg, transparent, transparent 130px, #b8cdd706 131px), repeating-linear-gradient(90deg, transparent, transparent 160px, #b8cdd706 161px); transform: perspective(550px) rotateX(35deg) scale(2); }
.preview-label { position: absolute; top: 32px; left: 36px; font-size: 12px; letter-spacing: 2px; color: #71838f; }
.preview-note { position: absolute; bottom: 32px; width: 100%; text-align: center; color: #71838f; font-size: 12px; }
#sw_root { display: flex; align-items: center; justify-content: center; }
.root, #sw_root { pointer-events: none; }
.menu-box { pointer-events: auto; overflow: hidden; }
.window-header, .heading, .menu-footer, .item, .category { align-items: center; }
.map-thumbnail { position: relative; overflow: hidden; display: flex; align-items: center; }
.sw-preview { position: absolute; top: 50%; left: 50%; margin: -360px 0 0 -384px; }
.sw-mask { position: absolute; inset: 0; }
.map-artwork { position: absolute; inset: 0; }
.category { display: flex; }
.nav-btn, .page-btn, .close-btn { display: flex; align-items: center; justify-content: center; }
.item-body { overflow: hidden; }
.menu-title, .item-text, .item-comment, #sw_operator, #sw_context { overflow: hidden; }
.footer-text { overflow: hidden; }
#toast { position: absolute; bottom: 112px; left: 50%; transform: translateX(-50%); padding: 12px 24px; border: 1px solid #98c8bc40; border-radius: 4px; background: #17211f; color: #b4cec5; display: none; }
#reopen { position: absolute; inset: 0; margin: auto; width: 200px; height: 48px; border: 1px solid #98c8bc40; border-radius: 4px; background: #17211f; text-align: center; display: none; }
.vote-heading, .vote-stat { justify-content: center; }
.vote-timer, .vote-meta { align-items: center; }
.vote-count, .vote-percent { line-height: 1.1; }
#sw_root.map-vote { justify-content: flex-start; }
.map-vote:not(.vote-active) .menu-box { pointer-events: none; }
.map-vote .workspace { flex: none; width: 100%; }
.map-vote .item-body, .map-vote .vote-heading { line-height: 1.24; }
.map-vote .keep-hint, .map-vote .keep-title, .vote-title { overflow: hidden; }
.map-vote .keep-thumbnail, .map-vote .vote-key { justify-content: center; align-items: center; }
.vote-clock > div { position: absolute; }
.clock-minute { left: 50%; transform: translateX(-50%); }
.map-vote .page-btn span, .map-vote .close-btn span { line-height: 1; }
.map-vote .item-text { font-family: "Noto Sans Mono CJK SC", monospace; }
.map-vote .item, .map-vote .close-btn, .map-vote .page-btn { padding-block: 0; }
'''
script = r'''
const $ = id => document.getElementById(id);
const text = (id, value) => { $(id).textContent = value; };
const maps = Object.entries({kz_angina:'3636272568',kz_angina_x:'3746453872',kz_antimony:'3609954118',kz_asteroid_beach:'3771237485',kz_avalon:'3583337319',kz_bayharborbhopper:'3593758954',kz_bhop_apricity:'3514400945',kz_bhop_majka:'3764093804',kz_bhop_slide:'3636997995'});
const people = ['XBDJ', 'Alice', '山海', 'KZ enjoyer', '夜航星', 'a_very_long_player_name_for_layout_check', '青空'];
const thumbnailClasses = {};
Promise.all(maps.map(async ([name,id])=>{ const hash=await crypto.subtle.digest('SHA-256',new TextEncoder().encode('workshop:'+id)); thumbnailClasses[id]='map-thumb-'+Array.from(new Uint8Array(hash)).map(x=>x.toString(16).padStart(2,'0')).join('').slice(0,16); })).then(()=>{ if(compactMode) drawCompactCard(); else render(); });
const reservationMode = new URLSearchParams(location.search).get('menu')==='reservation';
const voteMode = new URLSearchParams(location.search).get('menu')==='rtv';
const forceMode = !voteMode && new URLSearchParams(location.search).get('menu')==='map';
const prefixMode = forceMode || (!voteMode && new URLSearchParams(location.search).get('menu')==='prefix');
const prefix = (new URLSearchParams(location.search).get('prefix')||'kz_a').trim();
const compactMode = voteMode || prefixMode;
const stack = [];
let activeCategory = 0;
const item = (name, comment, action, danger=false, disabled=false) => ({name, comment, action, danger, disabled});
function push(title, comment, items, layout='list') { stack.push({title,comment,items,layout,page:0}); render(); }
function toast(message) { text('toast', '预览：'+message); $('toast').style.display='block'; clearTimeout(window.toastTimer); window.toastTimer=setTimeout(()=>$('toast').style.display='none',3500); }
function selectCategory(index) { activeCategory=index; stack.length=0; if(index===0) players(); else if(index===1) mapManagement(); else if(index===2) banFilters(); else serverMenu(); }
function home() { if(compactMode) { compactPage(); return; } if(reservationMode) { stack.length=0; reservation(); } else selectCategory(0); }
function reservation() {
 const ckzNub=[2,3,null,5,1,6,4,7,8], ckzPro=[3,null,4,6,2,7,5,8,9], vnlNub=[4,null,2,6,3,7,5,8,9], vnlPro=[5,6,null,7,4,8,6,9,10]; // Illustrative preview data, not real map ratings.
 const items=maps.map(([name,id],i)=>({...item(name,'作者信息不可用 · '+name,()=>{
  toast('已预定 '+name+'，使用 !rtv 同意换图'); $('sw_root').classList.add('hidden'); $('reopen').style.display='block';
 }), map:true, ckzNub:ckzNub[i], ckzPro:ckzPro[i], vnlNub:vnlNub[i], vnlPro:vnlPro[i], workshopId:id}));
 push('预定下一张地图','点击地图即可预定。预定后，玩家使用 !rtv 同意换图。',items,'map-picker');
}

// Sample data only. Compact layouts use hold-E mouse interaction.
const english = new URLSearchParams(location.search).get('lang')==='en';
let compactMaps=maps.map(([name,id],i)=>({
 name,id,ckz:[1,2,4,4,5,3,null,6,7][i],vnl:[2,4,5,3,6,1,8,null,7][i],votes:[2,1,0,3,1,0,0,0,0][i]
})).filter(map=>!prefixMode || map.name.toLowerCase().includes(prefix.toLowerCase()) || map.id===prefix);
if(prefixMode && new URLSearchParams(location.search).get('sample')==='duplicates') {
 compactMaps=Array.from({length:23},(_,i)=>({
  ...compactMaps[i%compactMaps.length], name:prefix, imageId:maps[i%maps.length][1],
  id:i===0?'3636272568':String(3900000000+i), ckz:i===0?1:null, vnl:i===0?2:null
 }));
}
const keep={name:english?'Keep current map':'保持当前地图',votes:1};
const compactPages=Math.ceil(compactMaps.length/5);
let compactIndex=0, voteClock=58, voteInterval=null;
function tierClass(t) { if(t==null) return ''; if(t<=2) return 'tier-green'; if(t===3) return 'tier-lime'; if(t===4) return 'tier-amber'; if(t===5) return 'tier-orange'; return 'tier-red'; }
function compactPage() {
 clearInterval(voteInterval); voteClock=58; compactIndex=0;
 if(!compactMaps.length) { closeCompact(); toast((english?'No maps found: ':'未找到地图：')+prefix); return; }
 $('sw_root').className='map-vote'; $('reopen').style.display='none';
 $('sw_root').classList.toggle('single-page',compactPages===1);
 for(const id of ['sw_sidebar','sw_comment','sw_home','sw_back']) $(id).classList.add('hidden');
 $('sw_vote_heading').classList.remove('hidden');
 for(const id of ['sw_vote_timer_box','sw_keep']) $(id).classList.toggle('hidden',prefixMode);
 if(prefixMode) {
  text('sw_vote_eyebrow',forceMode?(english?'ADMIN · FORCE MAP CHANGE':'管理员 · 强制换图'):(english?'MAP RESERVATION':'地图预定'));
  text('sw_vote_title',prefix+' · '+(english?'Matches: '+compactMaps.length:'匹配 '+compactMaps.length+' 张地图'));
  text('sw_footer',forceMode?(english?'Hold and click to change now':'按住并点击立即换图'):(english?'Hold and click to reserve':'按住并点击地图预定'));
 } else {
  text('sw_vote_eyebrow',english?'MAP VOTE':'地图投票'); text('sw_vote_title',english?'Pick the next map':'选择下一张地图');
  text('sw_footer',english?'Hold and click to vote':'按住并点击选项投票');
 }
 text('sw_close_text','×'); text('sw_prev_text','‹'); text('sw_next_text','›');
 text('sw_keep_text',keep.name); text('sw_keep_hint',english?'Time limit stays the same':'继续游玩，剩余时间不变');
 $('sw_prev').onclick=()=>{compactIndex--;drawCompactCard();};
 $('sw_next').onclick=()=>{compactIndex++;drawCompactCard();};
 $('sw_keep').onclick=()=>selectCompactMap(keep);
 $('sw_close').onclick=closeCompact;
 drawCompactCard();
 if(voteMode) voteInterval=setInterval(()=>{voteClock--;drawVoteClock();if(voteClock<=0) closeCompact();},1000);
}
function drawVoteClock() {
 text('sw_vote_timer',Math.floor(voteClock/60)+':'+String(voteClock%60).padStart(2,'0'));
}
function drawCompactCard() {
 const total=compactMaps.reduce((sum,v)=>sum+v.votes,keep.votes);
 function stats(id,v) {
  text(id+'_votes',v.votes);
  text(id+'_percent',(total?Math.round(v.votes*100/total):0)+'%');
 }
 if(voteMode) { stats('sw_keep',keep); drawVoteClock(); }
 text('sw_page',(compactIndex+1)+' / '+compactPages);
 for(const [id,off] of [['sw_prev',compactIndex===0],['sw_next',compactIndex===compactPages-1]]) {
  $(id).disabled=off; $(id).classList.toggle('disabled',off);
 }
 for(let i=0;i<5;i++) {
  const id='sw_item'+i, row=$(id), v=compactMaps[compactIndex*5+i];
  row.classList.toggle('hidden',!v); row.disabled=!v;
  if(!v) continue;
  $(id+'_vote_stat').classList.toggle('hidden',prefixMode);
  for(const suffix of ['thumbnail','vote_meta']) $(id+'_'+suffix).classList.remove('hidden');
  $(id+'_artwork').className='map-artwork '+(thumbnailClasses[v.imageId||v.id]||'');
  text(id+'_no_image',english?'No preview':'暂无图片'); text(id+'_text',v.name); if(voteMode) stats(id,v);
  for(const [suffix,tier,label] of [['ckz_badge',v.ckz,'CKZ NUB '],['vnl_badge',v.vnl,'VNL NUB ']]) {
   const badge=$(id+'_'+suffix); badge.className=('vote-tier '+tierClass(tier)).trim(); badge.textContent=label+(tier==null?'T?':'T'+tier);
  }
  if(prefixMode) {
   const listed=compactIndex===0 && i===0;
   const source=$(id+'_source');
   source.className='vote-tier search-source'+(listed?' listed':'');
   source.textContent=listed?(english?'Listed':'已收录'):(english?'Workshop':'创意工坊');
   text(id+'_comment','ID '+v.id+' · '+(english?'By ':'作者 ')+['Lumen','North', '澄空', 'Eastwind', 'Sora'][i]);
  }
  row.onclick=()=>selectCompactMap(v);
 }
}
function closeCompact() {
 clearInterval(voteInterval);
 $('sw_root').classList.remove('vote-active');
 $('sw_root').classList.add('hidden'); $('reopen').style.display='block';
}
function selectCompactMap(choice) {
 if(!$('sw_root').classList.contains('vote-active')) return;
 closeCompact();
 const message=forceMode?(english?'Changing map to ':'正在切换到 '):prefixMode?(english?'Reserved ':'已预定 '):(english?'You voted for ':'已投票给 ');
 toast(message+choice.name);
}
if(compactMode) {
 document.addEventListener('click',event=>{
  if(event.target.closest('.menu-box') && !$('sw_root').classList.contains('vote-active')) event.stopPropagation();
 },true);
 window.addEventListener('keydown',event=>{
  if(event.code==='KeyE' && !event.repeat && !$('sw_root').classList.contains('hidden')) $('sw_root').classList.add('vote-active');
 });
 window.addEventListener('keyup',event=>{if(event.code==='KeyE') $('sw_root').classList.remove('vote-active');});
 window.addEventListener('blur',()=>$('sw_root').classList.remove('vote-active'));
}
function players() { push('玩家操作','选择在线玩家进行管理或观战。受保护的玩家仅可观战。',people.map((name,i)=>item(name+' ['+(i%2?'CT':'SPEC')+']',i===0?'目标受免疫等级保护。':'#'+i+'  ·  7656119800000000'+i,()=>actions(name),false,i===0))); }
function actions(name) { push('操作: '+name,'当前目标 · '+name,[
 item('观战该玩家','加入观战队伍，并切换至该玩家的第一人称视角',()=>{toast('正在观战 '+name);$('sw_root').classList.add('hidden');$('reopen').style.display='block';}),
 item('踢出','断开连接，玩家仍可重新加入',()=>confirm('踢出 '+name+'?', '即将踢出 '+name+'。玩家将立即断开连接，之后仍可重新加入。','确认踢出',()=>{toast('已踢出 '+name);home();},true),true),
 item('封禁','选择时长，限制玩家加入服务器',()=>durations(name),true),
 ...['处决','拍击（10 伤害）','重生','冻结（5 秒）','禁麦（默认时长）','禁言（默认时长）','沉默（默认时长）'].map(action=>item(action,'',()=>toast('已执行'+action+' · '+name))) ]); }
function durations(name) { push('封禁: '+name,'选择封禁时长，下一步核对并确认。',['30 秒','60 秒','1 小时','1 天','3 天','7 天','30 天','永久'].map(duration=>item(duration,'',()=>confirm('封禁 '+name+'?','即将封禁 '+name+'，时长：'+duration+'。确认后将断开连接并限制加入服务器。','确认封禁',()=>{toast('已封禁 '+name+' · '+duration);home();},true)))); }
// Demonstration state only: no server requests or real countdown run in this preview.
const mapState={paused:false,pending:'kz_angina'};
function mapManagement(replace=false) {
 if(replace) stack.pop();
 const status=mapState.paused?'地图更换已暂停 · XBDJ':mapState.pending?'等待换图：'+mapState.pending+' · 来源：rtv · 倒计时':'允许换图 · 当前没有待执行的换图';
 push('地图管理',status,[
  item('浏览并更换地图','选择服务器地图',()=>mapList()),
  item('立即取消本次换图','取消倒计时或下载后的切换；玩家可以重新发起投票。',()=>{mapState.pending=null;toast('本次换图已取消，已清空旧投票');mapManagement(true);}),
  item('立即暂停地图更换','取消当前换图，并阻止新的 RTV 和管理员换图，直到手动恢复。',()=>{mapState.paused=true;mapState.pending=null;toast('已暂停地图更换');mapManagement(true);},false,mapState.paused),
  item('恢复地图更换','恢复后需要重新投票，旧换图不会自动执行。',()=>{mapState.paused=false;toast('已恢复地图更换');mapManagement(true);},false,!mapState.paused),
  item('刷新换图状态','',()=>mapManagement(true))
 ]);
}
function serverMenu() { push('服务器管理','服务器状态与管理员设置',[
 item('当前服务器','kz_angina · 7 players',()=>{},false,true),
 item('我的管理员信息','',()=>push('我的管理员信息','XBDJ',[item('SteamID','76561198000000001',()=>{},false,true),item('权限组','owner',()=>{},false,true)])),
 item('重新加载管理员名单','',()=>toast('管理员名单已重新加载')),
 item('审计日志目录','data/plugins/sws2-cs2admin/audit',()=>{},false,true)
 ]); }
function mapList() {
 const items=maps.map(([name,id])=>({...item(name,'CKZ NUB ? / PRO ? | VNL NUB ? / PRO ? · Workshop ID: '+id,()=>confirm(
  '更换地图至 '+name+'?',
  '将切换至 '+name+'（'+id+'）。确认后开始 3 秒倒计时；未安装的工坊地图会先下载。',
  '确认更换地图',
  ()=>{if(mapState.paused){toast('地图更换已暂停，请先恢复');}else{mapState.pending=name;toast('开始换图 · '+name);}selectCategory(1);}
 )),map:true,workshopId:id}));
 push('地图管理','从配置的地图中选择。未安装的工坊地图会在确认后按需下载。',items,'map-picker');
}
// Sample history only; the native plugin queries SQLite asynchronously in bounded pages.
const banStatuses=['有效封禁','永久封禁','临时封禁','已过期','已解封','全部记录'];
const banHistory=Array.from({length:11},(_,i)=>({name:['山海','Alice','夜航星'][i%3]+' '+(i+1),steam:'76561198000000'+String(i+10).padStart(3,'0'),reason:'违反服务器规则',admin:'XBDJ',status:i<4?1:i<7?2:i<9?3:4}));
function banFilters() { push('封禁管理','搜索：!bans 昵称或SteamID --status=all；可组合管理员与日期条件。',banStatuses.map((name,status)=>item(name,'',()=>banResults(status,0)))); }
function banResults(status,page) {
 const records=banHistory.filter(x=>status===5||(status===0?x.status<3:x.status===status)), pages=Math.max(1,Math.ceil(records.length/3));
 const items=records.slice(page*3,page*3+3).map(ban=>item(ban.name+' · '+ban.steam,ban.reason+' · '+ban.admin,()=>banDetails(ban)));
 if(!items.length) items.push(item('没有符合条件的封禁记录','',()=>{},false,true));
 function move(next) { stack.pop(); banResults(status,next); }
 if(page>0) items.push(item('上一批记录','',()=>move(page-1)));
 if(page+1<pages) items.push(item('下一批记录','',()=>move(page+1)));
 push('封禁管理',banStatuses[status]+' · '+records.length+' 条记录 · 第 '+(page+1)+' / '+pages+' 页',items);
}
function banDetails(ban) {
 const items=[];
 if(ban.status<3) items.push(item('解封此玩家','核对记录并选择解封原因',()=>unbanReasons(ban)));
 for(const [name,value] of [['封禁原因',ban.reason],['执行管理员',ban.admin+' · 76561198000000001'],['封禁时间','2026-11-14 21:00:00'],['到期时间',ban.status===1?'永久':'2026-11-21 21:00:00']]) items.push(item(name,value,()=>{},false,true));
 push(ban.name,'SteamID: '+ban.steam,items);
}
function unbanReasons(ban) {
 const items=['误封纠正','申诉通过','管理员复核'].map(reason=>item(reason,'',()=>{
  confirm('解封此玩家','玩家：'+ban.name+' · '+ban.steam+'。原因：'+reason+'。','确认解封',()=>{ban.status=4;toast('已解封 '+ban.name);selectCategory(2);});
 }));
 push('解封此玩家','选择解封原因；自定义原因：!unban SteamID 原因。',items);
}
function confirm(title, comment, label, action, danger=false) { push(title,comment,[item(label,'',action,danger),item('取消','返回上一步',()=>{stack.pop();render();})],'confirmation'); }
function render() {
 const frame=stack.at(-1), size=frame.layout==='map-picker'?4:5, pages=Math.ceil(frame.items.length/size), rows=frame.items.slice(frame.page*size,(frame.page+1)*size);
 $('sw_root').className=(reservationMode?'':'sidebar ')+frame.layout;
 $('sw_sidebar').classList.toggle('hidden',reservationMode);
 text('sw_brand',reservationMode?'预定下一张地图':'管理员面板'); text('sw_operator','XBDJ'); text('sw_context', [reservationMode?'地图预定':'管理员面板',...stack.map(x=>x.title)].slice(-3).join('  /  '));
 text('sw_navigation','管理功能'); text('sw_sidebar_hint','选择功能，切换右侧操作内容。');
 for(let i=0;i<5;i++) {
  const el=$('sw_category'+i); el.className='category'+(i>3?' hidden':'')+(i===activeCategory?' selected':'');
  if(i<4) { text('sw_category'+i+'_text',['玩家操作','地图管理','封禁管理','服务器管理'][i]); el.onclick=()=>selectCategory(i); }
 }
 text('sw_title',frame.title); text('sw_comment_text',frame.comment); text('sw_count',frame.items.length+' 个选项'); text('sw_section',frame.layout==='confirmation'?'请核对操作信息':frame.layout==='map-picker'?'地图列表 · NUB 存点 / PRO 裸跳':'可用操作');
 text('sw_page',(frame.page+1)+' / '+pages); text('sw_footer','点击选项继续操作'); text('sw_home_text','首页'); text('sw_back_text','返回'); text('sw_close_text','关闭'); text('sw_prev_text','上一页'); text('sw_next_text','下一页');
 for(let i=0;i<5;i++) {
  const row=rows[i], el=$('sw_item'+i); el.className='item'+(!row?' hidden':'')+(row?.danger?' destructive':'')+(row?.disabled?' disabled':'')+(row?.map?' map-row':''); el.disabled=!row||!!row.disabled;
  $('sw_item'+i+'_thumbnail').classList.toggle('hidden',!row?.map); $('sw_item'+i+'_tiers').classList.toggle('hidden',!row?.map);
  $('sw_item'+i+'_artwork').className='map-artwork '+(thumbnailClasses[row?.workshopId]||'');
  for (const [suffix,key,label] of [['ckz_nub_tier','ckzNub','CKZ NUB'],['ckz_pro_tier','ckzPro','CKZ PRO'],['vnl_nub_tier','vnlNub','VNL NUB'],['vnl_pro_tier','vnlPro','VNL PRO']]) { text('sw_item'+i+'_'+suffix,row?.[key]?label+' 等级 '+row[key]:label+' 等级未知'); } text('sw_item'+i+'_no_image','暂无图片');
  if(!row) continue;
  text('sw_item'+i+'_text',row.name); text('sw_item'+i+'_comment',row.comment); text('sw_item'+i+'_action',row.disabled?'不可用':'选择');
  $('sw_item'+i+'_comment').classList.toggle('hidden',!row.comment); el.onclick=row.action;
 }
 $('sw_home').classList.add('hidden'); $('sw_back').classList.toggle('hidden',stack.length<2);
 $('sw_prev').disabled=frame.page===0; $('sw_next').disabled=frame.page===pages-1;
 $('sw_prev').classList.toggle('disabled',$('sw_prev').disabled); $('sw_next').classList.toggle('disabled',$('sw_next').disabled);
}
$('sw_prev').onclick=()=>{stack.at(-1).page--;render();}; $('sw_next').onclick=()=>{stack.at(-1).page++;render();};
$('sw_back').onclick=()=>{stack.pop();render();};
$('sw_close').onclick=()=>{$('sw_root').classList.add('hidden');$('reopen').style.display='block';};
$('reopen').onclick=()=>{$('reopen').style.display='none';home();};
function resize(){
 if(compactMode) {
  const scale=innerHeight/1080;
  $('stage').style.width=(innerWidth/scale)+'px';
  $('stage').style.transform='scale('+scale+')'; return;
 }
 const scale=Math.min(innerWidth/1920,innerHeight/1080);$('stage').style.transform='scale('+scale+')';$('stage').style.left=(innerWidth-1920*scale)/2+'px';$('stage').style.top=(innerHeight-1080*scale)/2+'px';}
window.addEventListener('resize',resize);home();resize();
if(forceMode) {
 document.querySelector('.preview-note').textContent='!map '+prefix+(english?' · Sample data · Hold E and click to change now':' · 示例数据 · 按住 E 并点击立即换图');
 text('reopen',english?'Reopen !map':'重新打开 !map');
} else if(prefixMode) {
 document.querySelector('.preview-note').textContent='!yd '+prefix+(english?' · Sample data · Hold E and click to reserve':' · 示例数据 · 按住 E 并点击地图预定');
 text('reopen',english?'Reopen !yd':'重新打开 !yd');
}
'''
script += "\nif(reservationMode) { document.querySelector('.preview-note').textContent='地图预定预览 · 等级为示例数据 · 游戏内使用 !yd 打开'; text('reopen','重新打开 !yd'); }\n"
script += "\nif(voteMode) { document.querySelector('.preview-note').textContent=english?'RTV preview · Sample data · Hold E and click to vote':'RTV 选票预览 · 示例数据 · 按住 E 并点击选项投票'; text('reopen',english?'Reopen !rtv':'重新打开 !rtv'); }\n"
output = '<!doctype html><html lang="zh-CN"><meta charset="UTF-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>SWS2 HUD · 交互预览</title><style>'+css+'\n'+adapter+'</style><div id="stage"><div class="game"></div><div class="preview-label">SWS2 / CUSTOM HUD</div>'+body+'<div class="preview-note">界面交互预览 · 示例数据 · 游戏内使用 !admin 打开</div><div id="toast" role="status"></div><button id="reopen">重新打开 !admin</button></div><script>'+script+'</script></html>'
(ROOT/'preview').mkdir(exist_ok=True)
(ROOT/'preview/index.html').write_text(output)
(ROOT/'preview/reservation.html').write_text(output.replace(
    "const reservationMode = new URLSearchParams(location.search).get('menu')==='reservation';",
    'const reservationMode = true;'))
(ROOT/'preview/rtv-vote.html').write_text(output.replace(
    "const voteMode = new URLSearchParams(location.search).get('menu')==='rtv';",
    'const voteMode = true;'))
print('Generated preview/index.html, preview/reservation.html and preview/rtv-vote.html from Panorama XML and CSS')
