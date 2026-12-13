// Arma src/engine/passives.lua: ids de pasivas del juego -> nodos del árbol actual de PoB.
// Correrlo cuando PoB cambie de árbol: node tools/passives.js <personaje.json> (después de compilar en dist/app).
const {spawn}=require("child_process"),fs=require("fs"),path=require("path"),os=require("os");
const root=path.join(__dirname,".."),pob=path.join(process.env.APPDATA,"Path of Building Community (PoE2)");
const tmp=fs.mkdtempSync(path.join(os.tmpdir(),"pob-passives-")),app=path.join(tmp,"app"),out=path.join(root,"src/engine/passives.lua");
fs.cpSync(path.join(root,"dist/app"),app,{recursive:true});
const api=path.join(app,"engine/api.lua"),src=fs.readFileSync(api,"utf8");
fs.writeFileSync(api,src+"\n"+fs.readFileSync(path.join(__dirname,"passives.lua"),"utf8"));
const p=spawn(path.join(app,"PobOverlay.exe"),["--engine",pob,path.join(tmp,"data")],{stdio:["pipe","pipe","inherit"]});
const send=(id,cmd,a)=>p.stdin.write(JSON.stringify({id,cmd,...a})+"\n");
let buf="";p.stdout.setEncoding("utf8");
p.stdout.on("data",d=>{buf+=d;let i;while((i=buf.indexOf("\n"))>=0){const m=JSON.parse(buf.slice(0,i));buf=buf.slice(i+1);
 if(m.error){console.error(m.error);process.exitCode=1;p.stdin.end();return}
 if(m.event==="ready")send(1,"loadCharacter",{json:fs.readFileSync(process.argv[2],"utf8")});
 else if(m.id===1)send(2,"passiveIds",{});
 else if(m.id===2){
  const e=Object.entries(m.result.nodes).sort((a,b)=>a[0]<b[0]?-1:1);
  fs.writeFileSync(out,`-- Generado por tools/passives.js. No editar a mano.\nreturn { tree = "${m.result.tree}", nodes = {\n`+e.map(([k,v])=>`[${JSON.stringify(k)}]=${v},`).join("\n")+"\n} }\n");
  console.log(e.length,"pasivas, árbol",m.result.tree);p.stdin.end()}
}});
p.on("exit",()=>fs.rmSync(tmp,{recursive:true,force:true}));
