const fs=require("fs");const j=JSON.parse(fs.readFileSync(".local/admin-bootstrap.json","utf8"));
console.log("keys:",Object.keys(j).join(", "));
console.log("email:",j.email||"(none)");
console.log("hasPassword:",!!j.password,"hasMfa:",!!j.mfaSecret);
