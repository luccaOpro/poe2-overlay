// Genera src/es.tsv: cómo se dice en inglés cada texto que el juego en español pone en un item copiado. Se corre a mano cuando sale un parche.
// node tools/spanish.js [carpeta con los datos ya bajados]   Datos: RePoE (https://repoe-fork.github.io/poe2/).
const fs=require("fs"),path=require("path"),site="https://repoe-fork.github.io/poe2/",local=process.argv[2];
const get=async(lang,f)=>{
 if(local)return JSON.parse(fs.readFileSync(path.join(local,lang,f+".json"),"utf8"));
 const r=await fetch(site+(lang==="es"?"Spanish/":"")+(/stat_desc/.test(f)?"stat_translations/":"")+f+".min.json");if(!r.ok)throw Error(f+" "+r.status);return r.json()};
const both=f=>Promise.all([get("en",f),get("es",f)]);
// "[Physical|físico]" se ve "físico"
const plain=s=>s.replace(/\[(?:[^\]|]*\|)?([^\]]*)\]/g,"$1");
const forms=n=>/<if:/.test(n)?[...n.matchAll(/\{([^}]*)\}/g)].map(m=>m[1]):[n];
const bad=n=>!n||/[<>{}\[\]\t\n]|DNT/.test(n);
const key=s=>s.replace(/\\n|\n/g," ").replace(/[+-]?(?:\{\d[^}]*\}|\d+(?:\.\d+)?)/g,"#").replace(/\s+/g," ").trim().toLowerCase();

// Rótulos del cliente: [español, inglés].
const labels=[["Nivel de objeto","Item Level"],["Tamaño de la pila","Stack Size"],["Engarces","Sockets"],["Calidad","Quality"],["Daño físico","Physical Damage"],["Daño elemental","Elemental Damage"],["Daño de rayo","Lightning Damage"],["Daño de hielo","Cold Damage"],["Daño de fuego","Fire Damage"],["Daño de caos","Chaos Damage"],["Probabilidad de impacto crítico","Critical Hit Chance"],["Ataques por segundo","Attacks per Second"],["Tiempo de recarga","Reload Time"],["Armadura","Armour"],["Evasión","Evasion Rating"],["Índice de evasión","Evasion Rating"],["Escudo de energía","Energy Shield"],["Barrera rúnica","Runic Ward"],["Probabilidad de bloqueo","Block chance"],["Espíritu","Spirit"],["Espacios para vial","Charm Slots"],["Radio","Radius"],["Limitado a","Limited to"],["Otorga la habilidad","Grants Skill"],["Nivel","Level"],["Nota","Note"],["Nivel del área","Area Level"],["Grado de la piedra guía","Waystone Tier"],["Resurrecciones disponibles","Revives Available"],["Tamaño de los grupos de monstruos","Pack Size"],["Monstruos mágicos","Magic Monsters"],["Monstruos raros","Rare Monsters"],["Probabilidad de que caigan piedras guía","Waystone Drop Chance"],["Rareza de objetos","Item Rarity"],["Rareza de los monstruos","Monster Rarity"],["Efectividad de los monstruos","Monster Effectiveness"],["Nivel de los monstruos","Monster Level"]];
const exact=[["Corrupto","Corrupted"],["Doblemente corrupto","Twice Corrupted"],["Reflejado","Mirrored"],["Santificado","Sanctified"],["Objeto fracturado","Fractured Item"],["No se puede modificar","Unmodifiable"],["Sin identificar","Unidentified"],["Prefijo profanado","Desecrated Prefix"],["Sufijo profanado","Desecrated Suffix"],["Único brillante","Foil Unique"],["Requisitos:","Requirements:"]];
const tags=[["Vida","Life"],["Maná","Mana"],["Armadura","Armour"],["Evasión","Evasion"],["Escudo de energía","Energy Shield"],["Defensas","Defences"],["Físico","Physical"],["Fuego","Fire"],["Hielo","Cold"],["Rayo","Lightning"],["Caos","Chaos"],["Elemental","Elemental"],["Daño","Damage"],["Ataque","Attack"],["Lanzador de hechizos","Caster"],["Velocidad","Speed"],["Atributo","Attribute"],["Esbirro","Minion"],["Resistencia","Resistance"],["Crítico","Critical"],["Estado alterado","Ailment"],["Gema","Gem"]];

(async()=>{
 const [[classE,classS],[baseE,baseS],[uniE,uniS],[gemE,gemS],[modE,modS],[augE],...files]=await Promise.all(["item_classes","base_items","uniques","skill_gems","mods","augments","stat_descriptions","endgame_map_stat_descriptions","tablet_stat_descriptions","sanctum_relic_stat_descriptions"].map(both));
 const out=[],seen=new Set(),add=(...r)=>{const l=r.join("\t");if(!seen.has(l)){seen.add(l);out.push(l)}};
 labels.forEach(([s,e])=>add("L",s,e));exact.forEach(([s,e])=>add("X",s,e));tags.forEach(([s,e])=>add("T",s,e));
 for(const k in classE)if(classE[k].name&&classS[k]?.name)add("C",plain(classS[k].name),plain(classE[k].name),k);
 const bases=Object.keys(baseE).filter(k=>baseS[k]&&!bad(baseE[k].name)&&!bad(baseS[k].name)&&!/^Hideout|Microtransaction/.test(baseE[k].item_class));
 const names=new Set(bases.filter(k=>baseE[k].release_state==="released").map(k=>baseS[k].name));
 for(const k of bases)if(baseE[k].release_state==="released"||!names.has(baseS[k].name))add("B",baseS[k].name,baseE[k].name,baseE[k].item_class,baseE[k].drop_level||0);
 for(const k in uniE)if(uniS[k]?.id===uniE[k].id&&!bad(uniE[k].name)&&!bad(uniS[k].name))add("U",uniS[k].name,uniE[k].name);
 for(const k in gemE){const e=gemE[k].base_item?.display_name,s=gemS[k]?.base_item?.display_name;if(!bad(e)&&!bad(s))add("G",s,e)}

 // Solo las propiedades que pueden estar en un item. Si dos frases en inglés comparten la española, va primero la que usan los items.
 const used=new Set(),seenText=new Set(),affix=new Map(),itemDomain=/^(item|misc|flask|desecrated|crafted|veiled|reforged|tablet|sanctum_relic)$/;
 for(const k in modE){
  const e=modE[k];if(!itemDomain.test(e.domain))continue;
  e.stats.forEach(s=>used.add(s.id));
  if(e.text)seenText.add(key(plain(e.text).replace(/\((-?[\d.]+)-(-?[\d.]+)\)/g,"$1")));
  if(!/^(prefix|suffix)$/.test(e.generation_type)||bad(e.name)||!modS[k])continue;
  for(const f of forms(modS[k].name)){
   const s=f.trim();if(bad(s))continue;
   const id=e.generation_type[0].toUpperCase()+"\t"+s;if(!affix.has(id))affix.set(id,new Map());
   const m=affix.get(id);if(!m.has(e.name))m.set(e.name,new Set());
   (e.text||"").split("\n").forEach(t=>t&&m.get(e.name).add(plain(t).replace(/\([-\d.]+-[-\d.]+\)/g,"1").replace(/[+-]?\d+(?:\.\d+)?/g,"#").toLowerCase()));
  }
 }
 for(const [id,m] of affix)for(const [name,texts] of m)add("A"+id.split("\t")[0],id.split("\t")[1],name,m.size>1?[...texts].join("|"):"");
 for(const k in augE)for(const c of Object.values(augE[k].categories||{}))(c.stats||[]).forEach(s=>used.add(s.id));

 // "+#" quiere decir que el juego escribe el signo.
 const sign=v=>plain(v.string).replace(/([+-]?)\{(\d)([^}]*)\}/g,(m,s,i,f)=>(s||(v.format[i]==="+#"||/\+/.test(f)?"+":""))+"{"+i+"}").replace(/\n/g,"\\n");
 const stats=new Map();
 files.forEach(([statE,statS])=>statE.forEach((e,i)=>{
  const s=statS[i];if(!s||s.ids.join()!==e.ids.join())return;
  if(!e.trade_stats?.length&&!e.ids.some(x=>used.has(x)))return;
  e.English.forEach((v,j)=>{const w=s.Spanish?.[j];if(!w||!w.string||!v.string)return;
   const es=sign(w),en=sign(v);if(/[\t]/.test(es+en))return;
   const k=es+"\t"+en;if(!stats.has(k))stats.set(k,{es,en,local:/^local_/.test(e.ids[0]),trade:!!e.trade_stats?.length,mod:seenText.has(key(en))})});
 }));
 const group=new Map();for(const s of stats.values()){const k=key(s.es);if(!group.has(k))group.set(k,[]);group.get(k).push(s)}
 for(const g of group.values())g.sort((a,b)=>b.mod-a.mod||b.trade-a.trade||b.en.length-a.en.length).forEach(s=>add("S",s.es,s.en,s.local?"L":""));
 fs.writeFileSync(path.join(__dirname,"../src/es.tsv"),out.join("\n")+"\n");
 const n={};out.forEach(l=>{const t=l.split("\t")[0];n[t]=(n[t]||0)+1});console.log(out.length,"filas",n);
})();
