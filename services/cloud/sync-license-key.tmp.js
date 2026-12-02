const fs=require("fs"), crypto=require("crypto");
const origDir="C:\\Users\\Administrator\\Desktop\\DEo\\doubao\\刀\\server";
const keys=["LICENSE_JWT_PRIVATE_KEY","LICENSE_JWT_PUBLIC_KEY","LICENSE_KEY_ID"];
function lines(p){return fs.readFileSync(p,"utf8").split(/\r?\n/);}
function rawOf(ls,k){const l=ls.find(x=>x.startsWith(k+"="));return l?l.slice(k.length+1):null;}
const o=lines(origDir+"\\.env"); let t=lines(".env");
const stamp=new Date().toISOString().replace(/[:.]/g,"-");
fs.copyFileSync(".env", ".env.bak-"+stamp);
for(const k of keys){
  const v=rawOf(o,k); if(v===null){console.log(k,"absent in source, skipped");continue;}
  const idx=t.findIndex(x=>x.startsWith(k+"="));
  if(idx>=0){t[idx]=k+"="+v;} else {t.push(k+"="+v);}
  console.log(k,"copied");
}
fs.writeFileSync(".env", t.join("\n"));
console.log("backup: .env.bak-"+stamp);
