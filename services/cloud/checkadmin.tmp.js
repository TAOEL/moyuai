const {PrismaClient}=require("@prisma/client");const p=new PrismaClient();
(async()=>{
 const ps=await p.adminPrincipal.findMany({include:{user:{select:{email:true}},grants:true}});
 console.log("admin principals:",ps.length);
 for(const x of ps) console.log(" -",x.user.email,"status="+x.status,"grants="+x.grants.map(g=>g.permission+"@"+g.scopeType).join(","));
 await p.$disconnect();
})().catch(e=>{console.log("ERR",e.message);process.exit(1)});
