import fs from "node:fs";
import path from "node:path";
import {
  ADMIN_PERMISSIONS,
  ADMIN_ROLES,
  SENSITIVE_OPERATIONS,
  permissionsForRole,
} from "../../src/admin/admin-policy";

const contractPath = path.join(__dirname, "..", "..", "..", "..", "contracts", "admin-policy.v1.json");
const contract = JSON.parse(fs.readFileSync(contractPath, "utf8")) as {
  permissions: Array<{ key: string }>;
  roles: Array<{ key: string; permissions: string[] }>;
  sensitiveOperations: Array<{ operation: string }>;
};

describe("admin policy constants match the approved contract", () => {
  it("declares the same permission keys", () => {
    expect(ADMIN_PERMISSIONS).toEqual(contract.permissions.map((permission) => permission.key));
  });

  it("declares the same roles and grants", () => {
    for (const role of contract.roles) {
      expect(permissionsForRole(role.key as keyof typeof ADMIN_ROLES)).toEqual(role.permissions);
    }
    expect(Object.keys(ADMIN_ROLES).sort()).toEqual(contract.roles.map((role) => role.key).sort());
  });

  it("declares the same sensitive operations", () => {
    expect(SENSITIVE_OPERATIONS).toEqual(
      contract.sensitiveOperations.map((operation) => operation.operation),
    );
  });

  it("does not grant release.write to non-owner roles", () => {
    for (const role of ["ops", "secops", "auditor"] as const) {
      expect(permissionsForRole(role)).not.toContain("release.write");
    }
    expect(permissionsForRole("owner")).toContain("release.write");
  });
});
