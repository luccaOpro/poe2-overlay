// Genera src/icons.tsv: qué dibujo le corresponde a cada base, único, gema y a lo que tiene precio (moneda, esencias, fragmentos...). Se corre a mano cuando sale un parche.
// node tools/icons.js   Datos e imágenes: RePoE (https://repoe-fork.github.io/poe2/). La app baja solo los que muestra.
const fs=require("fs"),path=require("path"),site="https://repoe-fork.github.io/poe2/";
const get=async f=>{const r=await fetch(site+f);if(!r.ok)throw Error(f+" "+r.status);return Object.values(await r.json())};
const worn=/^(Two Hand|One Hand|Ring|Belt|Helmet|Body Armour|Boots|Gloves|Jewel|Dagger|Spear|Claw|Warstaff|Flail|Wand|Staff|Bow|Crossbow|Sceptre|Talisman|TowerShield|Targe|CrestShield|Buckler|Focus|Quiver|Amulet|LifeFlask|ManaFlask|UtilityFlask|SoulCore)/;
const priced=/^(StackableCurrency|Breachstone|QuestItem|IncubatorStackable|ExpeditionLogbook|Expedition2Logbooks|MapFragment|VaultKey|PinnacleKey|AtlasCurrency|Omen|Uncut)/;
(async()=>{
 const rows=new Map(),add=(kind,name,dds)=>{const k=kind+"\t"+name;if(name&&dds&&!/\/(\.dds)?$/.test(dds)&&!/^\[|DNT/.test(name)&&!rows.has(k))rows.set(k,dds.replace(/\.dds$/,"").replace(/^Art\//,""))};
 const released=(a,b)=>(b==="released")-(a==="released");
 const bases=(await get("base_items.min.json")).sort((a,b)=>released(a.release_state,b.release_state));
 const addBases=(kind,test)=>bases.filter(b=>test.test(b.item_class)).forEach(b=>add(kind,b.name,b.visual_identity&&b.visual_identity.dds_file));
 addBases("item",worn);
 addBases("other",priced);
 (await get("uniques.min.json")).sort((a,b)=>a.is_alternate_art-b.is_alternate_art).forEach(u=>add("unique",u.name,u.visual_identity&&u.visual_identity.dds_file));
 (await get("skill_gems.min.json")).filter(g=>g.base_item).sort((a,b)=>released(a.base_item.release_state,b.base_item.release_state)).forEach(g=>add("gem",g.base_item.display_name,g.icon_dds_file));
 addBases("gem",/^Support Skill Gem$/);
 const out=[...rows].map(([k,v])=>k+"\t"+v).sort();
 fs.writeFileSync(path.join(__dirname,"../src/icons.tsv"),out.join("\n")+"\n");
 console.log(out.length,"iconos");
})();
