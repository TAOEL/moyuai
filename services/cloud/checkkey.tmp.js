const fs=require("fs"), path=require("path"), crypto=require("crypto");
function getVal(txt,k){const m=txt.match(new RegExp("^"+k+"=(.*)$","m"));if(!m)return null;let v=m[1].trim();if(v.startsWith('"')&&v.endsWith('"'))v=v.slice(1,-1);return v.replace(/\\n/g,"\n").trim();}
function fp(pem){const k=crypto.createPublicKey(pem);return crypto.createHash("sha256").update(k.export({format:"der",type:"spki"})).digest("base64url");}
const files=fs.readdirSync(".").filter(f=>f===".env"||f.startsWith(".env.bak"));
const fps={};
for(const f of files){try{const t=fs.readFileSync(f,"utf8");const p=getVal(t,"LICENSE_JWT_PUBLIC_KEY");if(p){const v=fp(p);fps[v]=f;console.log(f,"fp=",v.slice(0,16));}}catch(e){console.log(f,"skip",e.message);}}
const {PrismaClient}=require("@prisma/client");const p=new PrismaClient();
p.keyIdRecord.findMany({orderBy:{firstActivatedAt:"asc"}}).then(rows=>{
  if(!rows.length) console.log("DB: no rows");
  for(const r of rows) console.log("DB kid="+r.kid,"status="+r.status,"fp="+r.publicKeyFingerprint.slice(0,16),"fromFile="+(fps[r.publicKeyFingerprint]||"NOT FOUND"));
}).catch(e=>console.log("ERR",e.message)).finally(()=>p.$disconnect());
