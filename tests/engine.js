// Prueba el motor contra una build real o un personaje importado, y opcionalmente una guía del Build Planner:
// node tests/engine.js <build.xml|personaje.json> [guia.build]
// Con una guía, también prueba las demás .build de su carpeta.
const {spawn}=require("child_process"),fs=require("fs"),path=require("path"),os=require("os"),assert=require("assert");
const root=path.join(__dirname,".."),pob=path.join(process.env.APPDATA,"Path of Building Community (PoE2)");
const dataDir=fs.mkdtempSync(path.join(os.tmpdir(),"pob-overlay-test-"));
const xml=fs.readFileSync(process.argv[2],"utf8");
const p=spawn(process.env.APP||path.join(root,"dist/app/PobOverlay.exe"),["--engine",pob,dataDir],{stdio:["pipe","pipe",process.env.VERBOSE?"inherit":"ignore"]});
let buf="",id=0;const wait=new Map();let ready;const isReady=new Promise(r=>ready=r);
p.stdout.setEncoding("utf8");p.stdout.on("data",d=>{buf+=d;let i;while((i=buf.indexOf("\n"))>=0){const m=JSON.parse(buf.slice(0,i));buf=buf.slice(i+1);if(m.event==="ready")ready();else if(m.event){console.error(m);process.exit(1)}else wait.get(m.id)(m)}});
const call=(cmd,a={})=>new Promise((ok,no)=>{const n=++id;wait.set(n,m=>m.error?no(Error(cmd+": "+m.error)):ok(Object.assign(m.result,{ms:m.ms})));p.stdin.write(JSON.stringify({id:n,cmd,...a})+"\n")});
const isJson=process.argv[2].endsWith(".json");
const same=(a,b,msg)=>assert.deepEqual({...a,ms:0},{...b,ms:0},msg);
const near=(a,b,tol,msg)=>assert(Math.abs(a-b)<=Math.max(1,Math.abs(b))*tol,msg+": "+a+" vs "+b);
const ring="Item Class: Rings\r\nRarity: Rare\r\nPrueba Anillo\r\nRuby Ring\r\n--------\r\nItem Level: 60\r\n--------\r\n+25% to Fire Resistance (implicit)\r\n--------\r\n+60 to maximum Life\r\n+30% to Cold Resistance\r\n";
const ring2=ring+"Minions deal 30% increased Damage\r\n30% increased Damage\r\n";
const sword="Item Class: One Hand Swords\r\nRarity: Rare\r\nPrueba Espada\r\nShortsword\r\n--------\r\nPhysical Damage: 30-50\r\nCritical Hit Chance: 5.00%\r\nAttacks per Second: 1.50\r\n--------\r\nSockets: S S\r\n--------\r\nItem Level: 60\r\n--------\r\n+10% to Fire Resistance (rune)\r\n--------\r\n+25 to maximum Life\r\n20% increased Physical Damage\r\n";

// Varias habilidades: Full DPS, incluidos los esbirros.
async function fullDps(s){
 const n=s.skills.length,initial=s.skills.filter(k=>k.inFullDps).map(k=>k.index);
 assert(s.skills.every(k=>typeof k.inFullDps==="boolean"&&k.count>=1));
 const base=s.summary;
 const all=await call("setFullDps",{indexes:s.skills.map(k=>k.index),league:"Prueba"});
 assert.equal(all.league,"Prueba");assert.equal(all.summary.dpsKind,"total");assert(all.skills.every(k=>k.inFullDps));
 assert(all.fullDps.length>0&&all.fullDps.every(r=>r.name&&r.dps>0&&r.count>=1));
 near(all.summary.dps,all.fullDps.reduce((a,r)=>a+r.dps*r.count,0),0.02,"el total es la suma de las filas");
 if(base.dpsKind!=="total")assert(all.summary.dps>=base.dps*0.999,"sumar habilidades no baja el daño");
 console.log("full dps",n,"grupos",Math.round(all.ms),"ms | antes",Math.round(base.dps),base.dpsKind,"| total",Math.round(all.summary.dps),"|",all.fullDps.length,"filas");
 const d=await call("skillDamage");
 if(d.skills.some(k=>k.minion)){
  near(all.summary.dps,d.skills.reduce((a,k)=>a+k.dps,0),0.1,"los esbirros suman en el total");
  assert(all.fullDps.some(r=>r.part&&r.part.includes(":")),"hay una fila de esbirro");
 }
 const only=await call("setFullDps",{indexes:[n]});
 assert.equal(only.mainSkill,n,"si la principal no está en la lista pasa a la primera");
 assert(only.skills.filter(k=>k.inFullDps).length===1&&only.skills[n-1].inFullDps);
 if(n>1){const two=await call("setFullDps",{indexes:[1,n]});assert.equal(two.mainSkill,n,"si la principal está en la lista no cambia");assert.equal(two.skills.filter(k=>k.inFullDps).length,2)}
 const marked=(await call("state")).skills.filter(k=>k.inFullDps).length;
 await assert.rejects(call("setFullDps",{indexes:[1,n+1]}),/no existe/);
 assert.equal((await call("state")).skills.filter(k=>k.inFullDps).length,marked,"un índice inválido no cambia nada");
 // comparar usa Full DPS y muestra la línea de PoB
 await call("setFullDps",{indexes:s.skills.map(k=>k.index)});
 const c=await call("compare",{text:ring2});assert(c.recognized);
 const lines=c.results.flatMap(r=>r.player.filter(x=>x.label==="Full DPS"));
 if(all.summary.dps>0&&lines.length){
  assert(lines.every(x=>x.value&&typeof x.good==="boolean"),"línea Full DPS en la comparación");
  assert(c.results.some(r=>typeof r.dpsPct==="number"&&Math.sign(r.dpsPct)===(r.player.find(x=>x.label==="Full DPS")?.good?1:-1)),"el porcentaje sale de Full DPS");
 }else if(all.summary.dps>0)console.log("  (el anillo de prueba no cambia el Full DPS de esta build)");
 console.log("compare con Full DPS:",lines.map(x=>x.value+" "+x.label+(x.pct?" ("+x.pct+"%)":"")).join(" | "));
 const none=await call("setFullDps",{indexes:[]});
 assert(none.skills.every(k=>!k.inFullDps)&&!none.fullDps);
 await call("setFullDps",{indexes:initial});await call("setMainSkill",{index:s.mainSkill});
 same(await call("state"),s,"vuelve al estado original");
}

// Penalización de resistencias por acto.
async function actTests(s){
 assert.equal(s.act.options.length,7);assert.deepEqual(s.act.options.map(o=>o.value),[0,-10,-20,-30,-40,-50,-60]);
 assert.equal(s.act.value,s.act.options[s.act.index-1].value);
 console.log("acto:",s.act.label,"índice",s.act.index,s.act.auto?"(estimado)":"");
 const a=await call("setAct",{act:5,league:"x"}),b=await call("setAct",{act:6});
 assert.equal(a.league,"x");assert.equal(a.act.index,5);assert.equal(a.act.value,-40);assert.equal(a.act.auto,false);assert.equal(b.act.value,-50);
 for(const e of ["fire","cold","lightning"]){
  // El tope efectivo puede ser menor que 75. Comparar antes de aplicar el límite.
  assert.equal(b.resistTotals[e]-a.resistTotals[e],-10,e+" baja exactamente la diferencia de penalizaciones");
 }
 await assert.rejects(call("setAct",{act:0}),/Acto/);await assert.rejects(call("setAct",{act:8}),/Acto/);
 assert.equal((await call("state")).act.index,6,"un acto inválido no cambia nada");
 await call("setAct",{act:s.act.index});
 if(isJson){
  const x=await call("loadCharacter",{json:xml,act:2});assert.equal(x.act.index,2);assert.equal(x.act.auto,false);
  const y=await call("loadCharacter",{json:xml});assert.equal(y.act.auto,true);assert.equal(y.act.index,s.act.index);
  await assert.rejects(call("loadCharacter",{json:xml,act:9}),/Acto/);
  await call("loadCharacter",{json:xml});
 }else assert.equal(s.act.auto,false,"una build guardada respeta su configuración");
}

// Filtros de la tienda.
// Item específico, propiedades obligatorias y prohibidas, y la carga con todo lo elegido en un paso.
async function exactTests(s){
 const Q=async(c,a)=>JSON.parse((await call(c,a)).query),group=(q,k)=>q.stats.find(g=>g.type===k);
 const {mods}=await call("tradeMods",{slot:"Boots"}),speed=mods.find(m=>m.text==="#% increased Movement Speed"&&m.kind==="explicit");
 assert(speed,"las botas ofrecen velocidad de movimiento");assert.equal(new Set(mods.map(m=>m.id)).size,mods.length,"sin repetidas");
 assert(mods.every(m=>["explicit","implicit","corrupted","pseudo"].includes(m.kind)&&m.text));
 const arma=await call("tradeBases",{slot:"Weapon 1"}),anillo=await call("tradeBases",{slot:"Ring 1"});
 assert(arma.bases.some(b=>b.name==="Rattling Sceptre"&&b.type==="Sceptre")&&anillo.bases.some(b=>b.name==="Ruby Ring"));
 assert(anillo.bases.every(b=>b.type==="Ring")&&anillo.uniques.length>0);
 assert((await call("tradeBases",{slot:"Weapon 2"})).bases.some(b=>b.type==="Shield"));
 const req=[{id:speed.id,min:20}],blk=[{id:mods[0].id}];
 const a=await Q("tradeSearch",{slot:"Weapon 1",type:"Rattling Sceptre",category:true,mirrored:false,priceMax:5});
 assert.equal(a.type,"Rattling Sceptre");assert.equal(a.filters.type_filters.filters.category.option,"weapon.sceptre");assert.equal(a.filters.misc_filters.filters.mirrored.option,"false");
 assert.equal((await Q("tradeSearch",{slot:"Amulet",name:"Astramentis"})).name,"Astramentis");
 // los pedidos tal como los arma la pestaña Tienda
 const g={slot:"Amulet",base:"Stellar Amulet",unique:"Astramentis"},ui={status:"securable",category:true,base:false,mods:[],defences:[]};
 const conUnico=await Q("tradeSearch",{...ui,slot:"Amulet",guide:g,rarity:"unique",name:"Astramentis",type:"Stellar Amulet"});assert.equal(conUnico.name,"Astramentis");assert.equal(conUnico.type,"Stellar Amulet");
 const quitado=await Q("tradeSearch",{...ui,slot:"Amulet",guide:g,rarity:"unique",name:false});assert(!quitado.name&&!quitado.type,"quitar el único lo saca de la búsqueda");
 const runas=await Q("tradeUpgrades",{slot:"Boots",runes:true,mirrored:false,status:"securable"});assert(runas.stats[0].filters.length>0);
 const b=await Q("tradeSearch",{slot:"Boots",type:arma.bases[0].name&&(await call("tradeBases",{slot:"Boots"})).bases[0].name,required:req,blocked:blk});
 assert.deepEqual(group(b,"and").filters,[{id:speed.id,value:{min:20}}]);assert.deepEqual(group(b,"not").filters,[{id:mods[0].id}]);
 const u=await Q("tradeUpgrades",{slot:"Weapon 1",type:"Rattling Sceptre",required:req,blocked:blk,priceMax:3});
 assert.equal(u.type,"Rattling Sceptre");assert.equal(u.filters.type_filters.filters.category.option,"weapon.sceptre");assert(group(u,"weight").filters.length>0&&group(u,"and").filters.length===1&&group(u,"not").filters.length===1);
 const five=await Q("tradeUpgrades",{slot:"Ring 1",required:Array(5).fill({id:"explicit.stat_3299347043"}),blocked:Array(5).fill({id:"explicit.stat_3299347043"}),priceMax:3});
 const filters=five.stats.reduce((n,g)=>n+g.filters.length,0);assert(62+4*filters+3<=200,"no pasa el límite de la tienda: "+filters);
 await assert.rejects(call("tradeUpgrades",{slot:"Ring 1",type:"No Existe"}),/base/);await assert.rejects(call("tradeBases",{slot:"Nada"}),/Lugar/);
 const again=await call("tradeUpgrades",{slot:"Ring 1"}),twice=await call("tradeUpgrades",{slot:"Ring 1"});assert.equal(again.query,twice.query);assert(twice.ms<60,"la segunda sale de lo guardado: "+twice.ms);
 same(await call("state"),s,"buscar no cambia el personaje");
 const labels=s.skills.map(k=>k.label),load=o=>isJson?call("loadCharacter",{json:xml,...o}):call("load",{xml,name:s.name,...o});
 if(labels.length>1){
  const one=await load({act:3,mainSkill:labels[1],fullDps:labels.slice(0,2)});
  await load({});await call("setMainSkill",{index:labels.indexOf(labels[1])+1});await call("setFullDps",{indexes:one.skills.filter(k=>k.inFullDps).map(k=>k.index)});const steps=await call("setAct",{act:3});
  assert.equal(one.act.value,steps.act.value);assert.equal(one.mainSkill,steps.mainSkill);near(one.summary.dps,steps.summary.dps,1e-6,"cargar en un paso da lo mismo");
  console.log("carga en un paso",Math.round(one.ms),"ms");
 }
 same({...await load({mainSkill:"no existe",fullDps:["nada"]}),league:0},{...s,league:0},"lo que no existe se ignora");
}

async function tradeTests(s){
 const f=await call("tradeFilters",{text:ring2});
 assert.equal(f.category.id,"accessory.ring");assert.equal(f.item.rarity,"RARE");assert.equal(f.item.ilvl,60);
 for(const m of f.mods)assert(m.key&&m.text&&["implicit","explicit","rune","enchant","pseudo"].includes(m.kind)&&m.ids.length>0&&typeof m.invert==="boolean"&&typeof m.isOption==="boolean",JSON.stringify(m));
 const life=f.mods.find(m=>m.text==="+60 to maximum Life");assert(life&&life.kind==="explicit"&&life.value===60);
 const imp=f.mods.find(m=>m.kind==="implicit");assert(imp&&imp.value===25);
 const pl=f.mods.find(m=>m.ids[0]==="pseudo.pseudo_total_life");assert(pl&&pl.value===60,"pseudo vida total");
 const pe=f.mods.find(m=>m.ids[0]==="pseudo.pseudo_total_elemental_resistance");assert(pe&&pe.value===55,"pseudo resistencia elemental total");
 console.log("filtros del anillo:",f.mods.length,"propiedades,",f.unsupported.length,"sin equivalente");
 const w=await call("tradeFilters",{text:sword});
 assert(["dps","pdps","crit","aps"].every(id=>w.defences.some(d=>d.id===id&&d.value>0)),"ids de arma");
 assert.equal(w.item.sockets,2);assert(w.mods.some(m=>m.kind==="rune"&&m.ids[0].startsWith("rune.")),"propiedad de runa");
 for(const it of s.items){
  const x=await call("tradeFilters",{slot:it.slot});
  assert(x.item.name&&x.category&&Array.isArray(x.mods)&&Array.isArray(x.defences)&&Array.isArray(x.unsupported),it.slot);
  if(["Helmet","Body Armour","Gloves","Boots"].includes(it.slot))assert(x.defences.length>0,"defensas de "+it.slot);
 }
 await assert.rejects(call("tradeFilters",{slot:"Ring 3"}),/No hay item/);

 // búsqueda con los filtros elegidos
 const lifeIds=life.ids,res=f.mods.find(m=>m.text==="+30% to Cold Resistance").ids;
 const q=JSON.parse((await call("tradeSearch",{text:ring2,category:true,base:true,rarity:"rare",status:"any",
  mods:[{ids:lifeIds,min:50},{ids:res,min:20,max:40},{ids:["explicit.stat_a"],min:10,max:30,invert:true},{ids:["explicit.stat_b","explicit.stat_c"],min:5},{ids:["explicit.stat_o|3"],min:3,isOption:true}],
  count:2,defences:[{id:"es",min:10},{id:"ar"}],ilvlMin:50,levelMax:40,sockets:1,qualityMin:5,corrupted:false,priceMin:1,priceMax:5,currency:"exalted"})).query);
 assert.equal(q.status.option,"any");assert.equal(q.type,"Ruby Ring");assert(!q.name);
 assert.deepEqual(q.filters.type_filters.filters,{category:{option:"accessory.ring"},rarity:{option:"rare"}});
 assert.deepEqual(q.filters.equipment_filters.filters,{es:{min:10},rune_sockets:{min:1}},"un filtro sin valores se omite");
 assert.deepEqual(q.filters.misc_filters.filters,{ilvl:{min:50},quality:{min:5},corrupted:{option:"false"}});
 assert.deepEqual(q.filters.req_filters.filters,{lvl:{max:40}});
 assert.deepEqual(q.filters.trade_filters.filters,{price:{option:"exalted",min:1,max:5}});
 const groups=q.stats.filter(g=>g.type==="count");assert.equal(groups.length,1,"con count todo va en un solo grupo");
 assert.equal(groups[0].value.min,2);
 assert.deepEqual(groups[0].filters.map(x=>x.id),[lifeIds[0],res[0],"explicit.stat_a","explicit.stat_b","explicit.stat_c","explicit.stat_o|3"]);
 assert.deepEqual(groups[0].filters[1].value,{min:20,max:40});
 assert.deepEqual(groups[0].filters[2].value,{min:-30,max:-10},"invert intercambia y niega");
 assert.deepEqual(groups[0].filters[5].value,{min:3,max:3},"opción");
 assert.deepEqual(q.stats.find(g=>g.type==="and").filters,[]);
 const big=JSON.parse((await call("tradeSearch",{text:ring2,mods:[{ids:lifeIds,min:1},{ids:res,min:1}],count:9})).query);
 assert.equal(big.stats.find(g=>g.type==="count").value.min,2,"count no pasa de las propiedades elegidas");
 // todas: las ambiguas siguen en su propio grupo
 const and=JSON.parse((await call("tradeSearch",{text:ring2,rarity:"any",mods:[{ids:lifeIds,min:50},{ids:["explicit.stat_a"],min:10,invert:true},{ids:["explicit.stat_b","explicit.stat_c"]}],count:null})).query);
 assert.deepEqual(and.stats,[{type:"and",filters:[{id:lifeIds[0],value:{min:50}},{id:"explicit.stat_a",value:{max:-10}}]},{type:"count",value:{min:1},filters:[{id:"explicit.stat_b"},{id:"explicit.stat_c"}]}]);
 assert(!and.filters&&!and.type&&!and.name,"sin filtros vacíos");
 assert.deepEqual(JSON.parse((await call("tradeSearch",{text:ring2})).query),{status:{option:"securable"},stats:[{type:"and",filters:[]}]});
 await assert.rejects(call("tradeSearch",{text:ring2,rarity:"raro"}),/Rareza/);
 await assert.rejects(call("tradeSearch",{text:ring2,status:"nada"}),/Estado/);
 assert(!JSON.parse((await call("tradeSearch",{text:ring2,rarity:"unique"})).query).name,"un item que no es único no busca por nombre");

 // mejoras: filtros extra y argumentos viejos
 const up=JSON.parse((await call("tradeUpgrades",{slot:"Ring 1",maxLevel:20,status:"available",priceMin:1,priceMax:20,currency:"exalted",levelMax:15,ilvlMin:10,corrupted:false,sockets:1,requiredMods:[{id:"explicit.stat_3299347043",min:30}]})).query);
 assert.equal(up.status.option,"available");assert.deepEqual(up.filters.trade_filters.filters.price,{option:"exalted",min:1,max:20});
 assert.equal(up.filters.req_filters.filters.lvl.max,15);assert.equal(up.filters.misc_filters.filters.ilvl.min,10);assert.equal(up.filters.misc_filters.filters.corrupted.option,"false");
 assert.equal(up.filters.equipment_filters.filters.rune_sockets.min,1);
 assert.deepEqual(up.stats.find(g=>g.type==="and").filters,[{id:"explicit.stat_3299347043",value:{min:30}}]);
 const old=JSON.parse((await call("tradeUpgrades",{slot:"Ring 1",maxLevel:20,maxPrice:5,currency:"chaos"})).query);
 assert.equal(old.status.option,"securable");assert.equal(old.filters.req_filters.filters.lvl.max,20);assert.equal(old.filters.trade_filters.filters.price.max,5);
 assert(!old.filters.misc_filters||!old.filters.misc_filters.filters.corrupted,"sin corrupted no hay filtro");
 const cor=JSON.parse((await call("tradeUpgrades",{slot:"Ring 1",corrupted:true})).query);
 assert.equal(cor.filters.misc_filters.filters.corrupted.option,"true");
 console.log("tienda: filtros, búsqueda y mejoras bien");
}

// Guía del Build Planner.
async function guideTests(s,file){
 const mk=over=>JSON.stringify({name:"g",author:"a",link:"l",ascendancy:"Huntress2",passives:[],skills:[],inventory_slots:[],...over});
 const markup=await call("guide",{level:10,json:mk({skills:[
  {id:"Metadata/Items/Gem/SkillGemWildProtector",level_interval:[1,100],additional_text:"<b>{<m>{Notes}}\r\n-------------------\r\n<s>{Usar <rgb(1, 2, 3)>{Foo <i>{{0}}} ya}",support_skills:[{id:"Metadata/Items/Gems/SupportGemMinionMeleeSplash",level_interval:[1,100]}]},
  {id:"Metadata/Items/Gems/SkillGemWildProtector",level_interval:[1,100]},
  {id:"Metadata/Items/Gems/SkillGemPainOffering",level_interval:[80,100]}]})});
 assert.equal(markup.level,10);assert.equal(markup.skills.length,2);
 assert.equal(markup.skills[0].name,"Wild Protector");assert.equal(markup.skills[1].name,"Wild Protector","mismo nombre con Gem y con Gems");
 assert.equal(markup.skills[0].notes,"Usar Foo {0} ya","marcas anidadas");assert.equal(markup.skills[0].supports.length,1);assert.equal(markup.unknownGems,0);
 assert.deepEqual(markup.upcoming,[{name:"Pain Offering",level:80}]);
 const none=await call("guide",{level:5,json:mk({skills:[{id:"Metadata/Items/Gem/NoExiste",level_interval:[1,100]}],passives:[{id:"no_existe",level_interval:[1,100]}]})});
 assert.equal(none.unknownGems,1);assert.equal(none.passives.unknown,1);assert.equal(none.passives.total,0);
 await assert.rejects(call("guide",{json:"[]"}),/guía/);
 if(!file)return;
 const json=fs.readFileSync(file,"utf8"),raw=JSON.parse(json.replace(/^﻿/,""));
 const g=await call("guide",{json});
 console.log("guía",raw.name,"| nivel",g.level,"| misma clase",g.sameClass,"| pasivos",g.passives.taken+"/"+g.passives.total,"sin resolver",g.passives.unknown,"| gemas sin resolver",g.unknownGems,"|",Math.round(g.ms),"ms");
 assert.equal(g.name,raw.name);assert.equal(g.level,s.level);assert.equal(typeof g.sameClass,"boolean");
 assert(g.passives.taken<=g.passives.total&&g.passives.next.length<=8&&g.passives.extra.length<=10);
 for(const n of g.passives.next)assert(n.name&&Array.isArray(n.stats)&&n.step>0&&typeof n.notable==="boolean");
 const steps=g.passives.next.map(n=>n.step);assert.deepEqual(steps,[...steps].sort((a,b)=>a-b),"en el orden de la guía");
 assert(g.upcoming.length<=5&&g.upcoming.every(u=>u.level>g.level));
 const clean=x=>!/[<>{}]|rgb\(/.test(x);
 for(const k of g.skills){
  assert(k.from<=g.level&&g.level<=k.to);assert(typeof k.have==="boolean"&&typeof k.enabled==="boolean"&&clean(k.name+k.notes));
  for(const u of k.supports)assert(typeof u.have==="boolean"&&clean(u.name));
 }
 const names=new Set(s.items.map(i=>i.slot).concat(["Weapon 1 Swap","Weapon 2 Swap","Charm 2","Charm 3","Flask 2","Weapon 1","Weapon 2"]));
 for(const sl of g.slots){assert(names.has(sl.slot),sl.slot);assert(Array.isArray(sl.required)&&Array.isArray(sl.optional)&&clean(sl.notes+sl.required.join()+sl.optional.join()),sl.slot)}
 assert(g.slots.length>0&&g.skills.length>0);
 const from=raw.skills[0].level_interval[0];assert.equal((await call("guide",{json,level:from})).level,from);
 console.log("  próximos pasivos:",g.passives.next.slice(0,3).map(n=>n.name).join(", "),"| de más:",g.passives.extra.slice(0,3).join(", "),"| habilidades:",g.skills.map(k=>k.name+(k.have?"":" (falta)")).join(", "));
}

// Estadísticas que se pueden pesar y búsquedas de mejoras con pesos propios.
async function weightTests(s){
 const {stats}=await call("tradeStats");
 assert(stats.length>=80,"la lista de PoB");
 assert(stats.every(x=>x.stat&&x.label&&typeof x.minion==="boolean"&&x.minion===x.stat.startsWith("Minion")));
 assert.equal(new Set(stats.map(x=>x.stat)).size,stats.length,"sin repetidas");
 assert.deepEqual(stats.slice(0,2).map(x=>x.stat),["FullDPS","CombinedDPS"],"en el orden de PoB");
 assert(!stats.some(x=>x.label==="Name"||x.label==="Offence/Defence"),"sin las que PoB no ofrece para items");
 const first=stats.findIndex(x=>x.minion);assert(first>0&&stats.slice(first).every(x=>x.minion)&&stats.slice(0,first).every(x=>!x.minion),"las de esbirro van al final");
 assert(["TotalEHP","Life","MinionLife","MinionSpeed"].every(id=>stats.some(x=>x.stat===id)));
 assert(!stats.some(x=>/^Minion.*DPS/.test(x.stat)),"PoB no pesa DPS de esbirro aparte");
 console.log("estadísticas para pesar:",stats.length,"| de esbirro:",stats.filter(x=>x.minion).length);

 const site=siteTexts();
 const texts=q=>[].concat(...q.stats.map(g=>g.filters)).map(f=>site[f.id]||f.id);
 const up=async(w,slot="Ring 1",extra={})=>{const r=await call("tradeUpgrades",{slot,weights:w,...extra});return JSON.parse(r.query)};
 const base=await call("state");
 const byDefault=await up(undefined),explicit=await up([{stat:"FullDPS",weight:1},{stat:"TotalEHP",weight:0.5}]);
 assert.deepEqual(byDefault,explicit,"sin pesos es daño 1 y vida efectiva 0,5");
 const life=await up([{stat:"Life",weight:1}]);
 const lt=texts(life);
 assert(lt.length>0&&lt.some(t=>/maximum Life/.test(t)),"solo vida busca vida: "+lt);
 assert(lt.every(t=>!/Minions? (deal|have)/.test(t)),"solo vida no busca daño de esbirros: "+lt);
 const minionLife=await up([{stat:"MinionLife",weight:1}]).then(q=>texts(q),e=>{assert.match(e.message,/Ninguna propiedad/);return null});
 if(minionLife)assert(minionLife.every(t=>/Minion|Strength|Dexterity|Intelligence|Attributes/.test(t))&&minionLife.some(t=>/Minion/.test(t)),"solo vida del esbirro busca propiedades de esbirro o atributos (hay pasivas que los convierten en vida de esbirro): "+minionLife);
 console.log("solo Life:",lt.slice(0,4).join(" | "));
 console.log("solo MinionLife:",minionLife?minionLife.join(" | "):"nada que mejore");
 const damage=await up([{stat:"FullDPS",weight:1}]);
 assert.notDeepEqual(damage,life,"pesos distintos dan búsquedas distintas");
 console.log("solo FullDPS:",texts(damage).slice(0,5).join(" | "));
 // los pesos más bajos no apagan una estadística: dos pesos distintos también mezclan distinto
 const mix=await up([{stat:"Life",weight:1},{stat:"FullDPS",weight:0.3},{stat:"TotalEHP",weight:0}]);
 assert(texts(mix).length>0);
 // la estadística con transform (daño recibido) y la que pide EHP se aceptan completas
 await up([{stat:"PhysicalTakenHit",weight:0.5},{stat:"PhysicalMaximumHitTaken",weight:0.5}],"Body Armour");
 // errores claros
 for(const [w,re] of [[[{stat:"Nada",weight:1}],/No conocemos/],[[{stat:"Life",weight:0}],/peso mayor/],[[],/peso mayor/],[[{stat:"Life",weight:2}],/entre 0 y 1/],[[{stat:"Life",weight:-0.5}],/entre 0 y 1/],[[{stat:"Life"}],/entre 0 y 1/],[[{stat:"Life",weight:1},{stat:"Life",weight:0.5}],/repetida/]])
  await assert.rejects(call("tradeUpgrades",{slot:"Ring 1",weights:w}),re,JSON.stringify(w));
 await assert.rejects(call("tradeUpgrades",{slot:"Ring 1",weights:[{stat:"Spirit",weight:1}]}),/Ninguna propiedad|^tradeUpgrades: /);
 // propiedades obligatorias con una o varias lecturas
 const req=await up([{stat:"Life",weight:1}],"Ring 1",{requiredMods:[{id:"explicit.stat_a",min:5},{ids:["explicit.stat_b","explicit.stat_c"]}]});
 assert(req.stats.find(g=>g.type==="and").filters.some(f=>f.id==="explicit.stat_a"&&f.value.min===5));
 const any=req.stats.find(g=>g.type==="count");assert.deepEqual(any.filters.map(f=>f.id),["explicit.stat_b","explicit.stat_c"]);assert.equal(any.value.min,1);
 same(await call("state"),base,"buscar con pesos no cambia el personaje");
 console.log("tienda: pesos propios bien");
}

// Lo que pide la guía, traducido a filtros de la tienda.
async function guideTradeTests(s,file){
 const site=siteTexts();
 const norm=t=>{let v=null,l=false;t=t.toLowerCase().replace(/\s*\(local\)\s*$/,()=>{l=true;return""}).replace(/\((-?\d+\.?\d*)--?\d+\.?\d*\)/g,"$1").replace(/[+-]?\d+\.?\d*/g,n=>{v=v??parseFloat(n);return"#"}).replace(/[+-]#/g,"#").replace(/ total to /g," total ").replace(/\s+/g," ");return{t,l,v}};
 const g=(slot,base,unique,required=[],optional=[])=>({slot,base,unique,required,optional});
 const f=await call("tradeGuide",g("Ring 1","Sapphire Ring",undefined,["# to maximum Life","(5-15)% to all Elemental Resistances"],["Pseudo +#% total Resistance","+100 to Spirit","Cosa que no existe","#% increased Cast Speed"]));
 assert.equal(f.guide,true);assert.equal(f.category.id,"accessory.ring");assert.equal(f.item.base,"Sapphire Ring");assert.equal(f.item.rarity,"RARE");
 assert.deepEqual(f.unsupported,["Cosa que no existe"]);
 const m=Object.fromEntries(f.mods.map(x=>[x.text,x]));
 for(const x of f.mods)assert(x.key&&["explicit","implicit","pseudo","rune","enchant","desecrated"].includes(x.kind)&&x.ids.length>0&&typeof x.required==="boolean"&&x.invert===false&&x.isOption===false,JSON.stringify(x));
 assert.equal(m["# to maximum Life"].required,true);assert(!("value" in m["# to maximum Life"])||m["# to maximum Life"].value==null,"sin número no hay mínimo");
 assert.equal(site[m["# to maximum Life"].ids[0]],"# to maximum Life");
 assert.equal(m["(5-15)% to all Elemental Resistances"].value,5,"un rango pide el extremo bajo");
 assert.deepEqual(m["Pseudo +#% total Resistance"].ids,["pseudo.pseudo_total_resistance"]);assert.equal(m["Pseudo +#% total Resistance"].kind,"pseudo");assert.equal(m["Pseudo +#% total Resistance"].required,false);
 assert.equal(m["+100 to Spirit"].value,100,"un número suelto es el mínimo");
 // local y general no se mezclan
 const w=await call("tradeGuide",g("Weapon 1","Makeshift Crossbow",undefined,["Weapon Filters Physical DPS"],["#% increased Physical Damage (local)","#% increased Attack Speed (local)","#% increased Attack Speed","#% increased Armour (local)","# to maximum Energy Shield (local)","# to maximum Energy Shield","(10-15)% reduced Attack Speed (local)","local_energy_shield_+% (local)"]));
 assert.deepEqual(w.defences,[{id:"pdps",label:"Physical DPS",required:true}]);assert.equal(w.category.id,"weapon.crossbow");
 const wm=Object.fromEntries(w.mods.map((x,i)=>[x.text,x]));
 assert(/\(Local\)$/.test(site[wm["#% increased Attack Speed (local)"].ids[0]]),"local usa el id local");
 assert(!/\(Local\)$/.test(site[wm["#% increased Attack Speed"].ids[0]]),"general usa el id general");
 assert.notEqual(wm["#% increased Attack Speed (local)"].ids[0],wm["#% increased Attack Speed"].ids[0]);
 assert(/\(Local\)$/.test(site[wm["# to maximum Energy Shield (local)"].ids[0]])&&!/\(Local\)$/.test(site[wm["# to maximum Energy Shield"].ids[0]]));
 assert.equal(wm["(10-15)% reduced Attack Speed (local)"].invert,true,"reduced es el mismo filtro negado");assert.equal(wm["(10-15)% reduced Attack Speed (local)"].value,10);
 assert.equal(wm["#% increased Energy Shield (Local)"].ids.length,1,"nombre interno de la propiedad, con su texto de la tienda");
 // base con prefijo, único, base que no existe, frascos
 const u=await call("tradeGuide",g("Weapon 1","Runemastered Ironhead Spear","Tyranny's Grip",["Weapon Filters Physical DPS"]));
 assert.equal(u.item.name,"Tyranny's Grip");assert.equal(u.item.base,"Ironhead Spear");assert.equal(u.item.rarity,"UNIQUE");assert.equal(u.category.id,"weapon.spear");
 const nb=await call("tradeGuide",g("Helmet","Casco Inventado"));
 assert.equal(nb.category.id,"armour.helmet");assert(!nb.item.base,"base que no existe: sin base");
 assert.equal((await call("tradeGuide",g("Flask 1","Giant Mana Flask"))).category.id,"flask.mana");
 assert.equal((await call("tradeGuide",g("Weapon 2","Emblem Crest Shield"))).category.id,"armour.shield","la base decide si es arma o mano secundaria");
 await assert.rejects(call("tradeGuide",{base:"Sapphire Ring"}),/lugar/);
 // piezas de la guía para el market: con la suma, base libre en armadura y joyas, exacta en armas
 const save=async a=>{const r=await call("marketSave",a);return r.query&&JSON.parse(r.query)};
 const boots=await save(g("Boots","Steelpoint Shoes",undefined,[],["# to maximum Life"])),sum=q=>q.stats.find(x=>x.type==="weight");
 assert(sum(boots)&&sum(boots).filters.length>0&&sum(boots).value.min===0,"botas con suma");assert(!boots.type&&boots.filters.type_filters.filters.category.option==="armour.boots","cualquier base");
 assert(boots.filters.req_filters.filters.lvl.max>0&&boots.filters.req_filters.filters.dex.max>=0,"que las pueda usar");assert(boots.stats[0].filters[0].disabled,"lo opcional va apagado");
 const arm=await save(g("Weapon 1","Rattling Sceptre",undefined,["# to Level of all Minion Skills"]));assert(sum(arm)&&arm.type==="Rattling Sceptre"&&!arm.stats[0].filters[0].disabled,"arma: base exacta y lo obligatorio activado");
 const uni=await save(g("Weapon 1","Runemastered Ironhead Spear","Tyranny's Grip"));assert(uni.name==="Tyranny's Grip"&&!sum(uni),"un único va por nombre");
 assert.equal(await save(g("Flask 1","Giant Mana Flask")),undefined,"un frasco sin filtros no se pasa");
 const exact=JSON.parse((await call("tradeSearch",{slot:"Boots",type:"Steelpoint Shoes",category:true,sum:true})).query);assert(exact.type==="Steelpoint Shoes"&&sum(exact),"base elegida con suma");
 assert(!sum(JSON.parse((await call("tradeSearch",{slot:"Boots",type:"Steelpoint Shoes",category:true})).query)),"sin pedirla no hay suma");
 for(const q of [boots,arm,exact])assert(62+4*q.stats.reduce((n,x)=>n+x.filters.length,0)<=200,"entra en el límite de la tienda");

 // buscar sin item
 const q=async(guide,extra={})=>JSON.parse((await call("tradeSearch",{guide,category:true,base:true,rarity:"any",...extra})).query);
 const r1=await q(g("Ring 2","Sapphire Ring"),{mods:[{ids:m["# to maximum Life"].ids,min:60}],status:"any"});
 assert.equal(r1.type,"Sapphire Ring");assert(!r1.name);assert.equal(r1.filters.type_filters.filters.category.option,"accessory.ring");
 assert.deepEqual(r1.stats[0].filters,[{id:m["# to maximum Life"].ids[0],value:{min:60}}]);
 const r2=await q(g("Weapon 1","Runemastered Ironhead Spear","Tyranny's Grip"),{rarity:"unique",mods:[]});
 assert.equal(r2.name,"Tyranny's Grip");assert.equal(r2.type,"Ironhead Spear");assert.equal(r2.filters.type_filters.filters.rarity.option,"unique");assert.equal(r2.filters.type_filters.filters.category.option,"weapon.spear");
 const r3=await q(g("Weapon 1 Swap","Spiked Club","Trenchtimbre"),{rarity:"unique",base:false});
 assert.equal(r3.name,"Trenchtimbre");assert(!r3.type);
 const r4=await q(g("Helmet","Casco Inventado"),{mods:[{ids:m["# to maximum Life"].ids}]});
 assert(!r4.type&&!r4.name&&r4.filters.type_filters.filters.category.option==="armour.helmet");
 assert.deepEqual(r4.stats[0].filters,[{id:m["# to maximum Life"].ids[0]}],"sin mínimo: solo exige la propiedad");
 const r5=await q(g("Weapon 1","Makeshift Crossbow"),{defences:[{id:"pdps",min:100}],levelMax:20});
 assert.deepEqual(r5.filters.equipment_filters.filters,{pdps:{min:100}});assert.equal(r5.filters.req_filters.filters.lvl.max,20);
 const r6=await q(g("Flask 1","Giant Mana Flask"));assert.equal(r6.filters.type_filters.filters.category.option,"flask.mana");
 await assert.rejects(call("tradeSearch",{guide:{base:"x"}}),/lugar/);

 if(!file)return;
 // todas las guías de la carpeta, todos los lugares sin importar el nivel
 const dir=path.dirname(file),sample=new Map();
 let total=0,mapped=0;const miss={},local={exact:0,general:0},unique={ok:0,none:[]};
 for(const name of fs.readdirSync(dir).filter(x=>x.endsWith(".build"))){
  const raw=JSON.parse(fs.readFileSync(path.join(dir,name),"utf8").replace(/^﻿/,""));
  for(const sl of raw.inventory_slots)delete sl.level_interval;
  const gd=await call("guide",{json:JSON.stringify(raw)});
  for(const sl of gd.slots){
   const r=await call("tradeGuide",g(sl.slot,sl.base,sl.unique,sl.required,sl.optional));
   assert(r.guide&&r.item&&r.category);
   assert.equal(r.mods.concat(r.defences).filter(x=>x.required).length,sl.required.length-r.unsupported.filter(x=>sl.required.includes(x)).length,"cuántas son obligatorias");
   const lines=sl.required.concat(sl.optional);total+=lines.length;mapped+=r.mods.length+r.defences.length;
   for(const x of r.unsupported)miss[x]=(miss[x]||0)+1;
   if(sl.unique){if(r.item.name===sl.unique&&r.item.base)unique.ok++;else unique.none.push(sl.unique)}
   for(const x of r.mods){
    const want=norm(x.text.replace(/^Pseudo\s+/i,"").replace(/reduced/g,x.invert?"increased":"reduced").replace(/\bless\b/g,x.invert?"more":"less"));
    const seen=new Set();
    for(const id of x.ids){
     assert(site[id]!==undefined,"id que la tienda no conoce: "+id);
     const have=norm(site[id]);
     assert.equal(have.t,want.t,x.text+" -> "+site[id]);
     if(want.l)(have.l?local.exact++:local.general++);else assert(!have.l,"general contra local: "+x.text);
     assert(id.startsWith(x.kind+"."),id);
    }
    if(!sample.has(x.text))sample.set(x.text,x.ids.map(i=>site[i]).join(" / ")+" ["+x.ids[0]+"]");
   }
  }
 }
 const pct=100*mapped/total;
 console.log("guía a filtros: "+mapped+" de "+total+" líneas ("+pct.toFixed(1)+"%), sin traducir:",JSON.stringify(miss));
 console.log("  (local): "+local.exact+" con id propio, "+local.general+" donde la tienda no separa la versión local | únicos con base:",unique.ok,unique.none.length?"sin base: "+unique.none:"");
 assert(pct>95,"se tiene que poder traducir más del 95%");
 console.log("  una docena de ejemplos:\n    "+[...sample].slice(0,40).filter((_,i)=>i%3===0).slice(0,12).map(([k,v])=>k+"  =>  "+v).join("\n    "));
}

function siteTexts(){
 const src=fs.readFileSync(path.join(pob,"Data","TradeSiteStats.lua"),"utf8"),out={};
 for(const m of src.matchAll(/\["id"\] = "([^"]+)",\s*\["text"\] = "((?:[^"\\]|\\.)*)"/g))out[m[1]]=m[2].replace(/\\n/g," ");
 return out;
}

async function extra(s){
 await fullDps(s);
 await actTests(s);
 await exactTests(s);
 await tradeTests(s);
 await guideTests(s,process.argv[3]);
 await weightTests(s);
 await guideTradeTests(s,process.argv[3]);
 same(await call("state"),s,"ninguna orden de lectura cambia el personaje");
}

(async()=>{
 const t=Date.now();await isReady;console.log("listo en",Date.now()-t,"ms");
 const s=await (isJson?call("loadCharacter",{json:xml}):call("load",{xml,name:"prueba"}));
 console.log("cargada",Math.round(s.ms),"ms |",s.class,s.ascendancy,"nivel",s.level,"|",s.items.length,"items",s.skills.length,"habilidades",s.stats.length,"estadísticas");
 console.log("resumen",s.summary,"avisos",s.warnings);
 const saved=Object.fromEntries([...xml.matchAll(/<PlayerStat ([^>]+)>/g)].map(m=>[/stat="([^"]+)"/.exec(m[1])[1],+/value="([^"]+)"/.exec(m[1])[1]]));
 for(const [a,b] of [["life","Life"],["es","EnergyShield"],["mana","Mana"],["ehp","TotalEHP"],["fire","FireResist"],["cold","ColdResist"]])console.log("  ",b,"motor",s.summary[a],"guardado por PoB",saved[b]);
 const d=await call("skillDamage");console.log("daño por habilidad",Math.round(d.ms),"ms");for(const k of d.skills)console.log("  ",k.index,s.skills[k.index-1].label,Math.round(k.dps),k.minion?"(esbirro)":"");
 const c=await call("compare",{text:ring});assert(c.recognized);assert(c.results.length>=2,"un anillo se compara en los dos lugares");
 const secondRing=ring2.replace("Prueba Anillo","Segundo Anillo").replace("+60 to maximum Life","+90 to maximum Life");
 const beforeRemoval=await call("state");
 for(const slot of ["Ring 1","Boots"]){
   const empty=await call("withoutSlot",{slot});
   for(const key of ["fire","cold","lightning","chaos"]){
     const r=empty[key];assert(r && Number.isFinite(r.cap) && Number.isFinite(r.total),key+" sin "+slot);
     assert.equal(r.minimum,Math.max(0,Math.ceil(r.cap-r.total)));
   }
 }
 same(await call("state"),beforeRemoval,"retirar una pieza no altera el personaje");
 assert((await call("compare",{text:ring,weights:[{stat:"NoExiste",weight:1}]})).fallback);
 const pair=await call("comparePair",{text:ring,secondText:secondRing,weights:[{stat:"TotalEHP",weight:1}]});
 assert(pair.recognized&&pair.items.length===2&&pair.tooltip.length>0);
 assert(pair.results.some(r=>r.slot==="Ring 1"&&r.secondSlot==="Ring 2"));
 assert(pair.results.some(r=>r.slot==="Ring 2"&&r.secondSlot==="Ring 1"));
 assert(pair.results.every(r=>r.slot!==r.secondSlot),"el par usa dos lugares diferentes");
 assert(new Set(pair.tooltip.map(line=>line.block)).size>=pair.results.length,"cada combinación tiene su bloque");
 for(const r of pair.results)near(r.score,r.ehpPct||0,0.001,"el resultado conjunto usa los pesos elegidos");
 const reversed=await call("comparePair",{text:secondRing,secondText:ring,weights:[{stat:"TotalEHP",weight:1}]});
 for(const r of pair.results){
  const sameSlots=reversed.results.find(x=>x.slot===r.secondSlot&&x.secondSlot===r.slot);
  assert(sameSlots,"invertir el orden de selección conserva la combinación");
  near(r.score,sameSlots.score,0.001,"la misma combinación da el mismo puntaje");
 }
 const withoutLife=await call("comparePair",{text:ring,secondText:secondRing.replace("+90 to maximum Life\r\n","")});
 assert(pair.results.every(r=>r.lifePct>withoutLife.results.find(x=>x.slot===r.slot&&x.secondSlot===r.secondSlot).lifePct),"PoB calcula el efecto de la segunda pieza");
 assert.equal((await call("comparePair",{text:ring,secondText:"hola"})).recognized,false);
 const amulet=ring.replace("Item Class: Rings","Item Class: Amulets").replace("Ruby Ring","Stellar Amulet");
 const triple=await call("comparePair",{text:ring,secondText:secondRing,thirdText:amulet});
 assert(triple.results.length>0 && triple.items.length===3);
 for(const c of triple.results){assert.equal(new Set(c.slots).size,3);assert(Number.isFinite(c.resists.fire.toCap))}
 const incompatible=await call("comparePair",{text:amulet,secondText:amulet.replace("Prueba Anillo","Otra pieza")});
 assert(incompatible.recognized&&incompatible.results.length===0,"dos amuletos no pueden ocupar la misma ranura");
 const {league,...expectedState}=s;
 same(await call("state"),expectedState,"comparar dos piezas conserva el personaje");
 console.log("anillo",Math.round(c.ms),"ms");for(const r of c.results)console.log("  ",r.slot,"reemplaza",r.replaces,"|",r.player.slice(0,6).map(x=>(x.good?"▲":"▼")+x.value+" "+x.label).join(", "));
 const tt=c.tooltip,eq=tt.filter(l=>/^Equipping this item in/.test((l.text||"").replace(/\^x[0-9A-F]{6}|\^\d/gi,"")));
 assert(tt.length>0&&tt.every(l=>l.sep||(l.text!==undefined&&l.size>0)),"el cuadro de PoB trae líneas con tamaño");
 assert(!tt[0].sep&&!tt[tt.length-1].sep&&tt.every((l,i)=>!(l.sep&&tt[i-1]&&tt[i-1].sep)),"sin separadores al borde ni repetidos");
 assert(!tt.some(l=>/Tip:/.test(l.text||"")),"sin consejos de teclado de PoB");
 assert(eq.length>=1&&eq.length<=c.results.length&&new Set(eq.map(l=>l.block)).size===eq.length,"un bloque por lugar");
 console.log("cuadro de PoB:",tt.length,"líneas,",eq.length,"lugares");
 assert.equal((await call("compare",{text:"hola"})).recognized,false);
 assert.equal((await call("compare",{text:"Item Class: Currency\nRarity: Currency\nChaos Orb\n--------\nStack Size: 1/20"})).recognized,false);
 for(const r of c.results)near(r.score,(r.dpsPct||0)+(r.ehpPct||0)/2,0.001,"puntaje con los pesos de siempre");
 for(const r of (await call("compare",{text:ring,weights:[{stat:"TotalEHP",weight:1}]})).results)near(r.score,r.ehpPct||0,0.001,"puntaje con pesos elegidos");
 assert((await call("compare",{text:ring,weights:[{stat:"NoExiste",weight:1}]})).results.every(r=>typeof r.score==="number"),"un peso viejo no rompe la comparación");
 if(s.items.some(i=>i.slot==="Weapon 2"&&/Shield/.test(i.base||""))){
  const sc=(await call("compare",{text:"Item Class: Sceptres\nRarity: Magic\nCoercive Stoic Sceptre\n--------\nSpirit: 100\n--------\nGrants Skill: Level 7 Discipline\n--------\nAllies in your Presence deal 30% increased Damage\n"})).results.find(r=>r.slot==="Weapon 1");
  assert(!sc.player.some(l=>l.label==="Block Chance"),"un cetro en la mano principal no saca el escudo");console.log("cetro con escudo: bien");
 }
 const before=await call("state");delete s.league;same(before,s,"comparar no cambia el personaje");
 await assert.rejects(call("setMainSkill",{index:999}));
 const times=[];for(let i=0;i<20;i++)times.push((await call("compare",{text:ring})).ms);times.sort((a,b)=>a-b);console.log("20 comparaciones: mediana",times[10].toFixed(1),"máx",times[19].toFixed(1));
 const sim=await call("tradeSimilar",{text:ring});const q=JSON.parse(sim.query);console.log("tienda parecido",Math.round(sim.ms),"ms",sim.used,"propiedades",sim.skipped,"sin equivalente",JSON.stringify(q));assert(sim.used>=2);
 for(const slot of ["Ring 1","Weapon 1","Boots"]){const u=await call("tradeUpgrades",{slot});const w=JSON.parse(u.query);console.log("tienda mejoras",slot,Math.round(u.ms),"ms",w.stats[0].filters.length,"propiedades",JSON.stringify(w).slice(0,260));assert(w.stats[0].filters.length>0)}
 same(await call("state"),s,"buscar no cambia el personaje");
 for(const slot of ["Weapon 1","Boots"]){const r=await call("runes",{slot});assert(r.list.length>0&&r.list.every((x,i)=>x.lines.length&&x.level<=s.level&&(!i||r.list[i-1].gain>=x.gain)));console.log("runas",slot,Math.round(r.ms),"ms",r.list.slice(0,3).map(x=>x.name).join(", "))}
 await assert.rejects(call("runes",{slot:"Nada"}));
 for(const slot of ["Ring 1","Boots"]){
  const x=await call("tradePriority",{slot});
  assert.equal(x.slot,slot);assert(x.mods.length>0&&x.mods.length<=3);
  assert.equal(x.mods.length,new Set(x.mods).size);assert(Number.isFinite(x.margin));
  near(x.margin,x.potential-x.threshold,1e-5,"prioridad relativa al umbral equipado");
 }
 {const r=await call("topMods",{slot:"Ring 1"});assert(r.list.length>0&&r.list[0].gain<=100&&r.list.every(x=>x.text&&x.value));console.log("propiedades",Math.round(r.ms),"ms",r.list.slice(0,3).map(x=>x.text).join(", "))}
 {const k=d.skills.slice().sort((a,b)=>b.dps-a.dps)[0];const r=await call("supports",{index:k.index});assert(r.damage>0&&r.list.length>0&&r.list.every(x=>x.pct>0&&!r.current.some(c=>c.name===x.name)));console.log("soportes",Math.round(r.ms),"ms",r.list.slice(0,3).map(x=>x.name).join(", "))}
 same(await call("state"),s,"los consejos no cambian el personaje");
 await extra(s);
 p.stdin.end();p.on("exit",c=>{fs.rmSync(dataDir,{recursive:true,force:true});console.log("OK, salida",c)});
})().catch(e=>{console.error(e);p.kill();setTimeout(()=>{fs.rmSync(dataDir,{recursive:true,force:true});process.exit(1)},500)});
