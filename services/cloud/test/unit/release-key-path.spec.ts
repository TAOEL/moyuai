import os from "node:os";
import path from "node:path";
import { assertReleaseKeyDirectoryOutsideRepository } from "../../scripts/release-key-path";

describe("T4-07 release key output boundary", () => {
  const repository = path.join(os.tmpdir(), "t4-07-boundary-repo");
  const external = path.join(os.tmpdir(), "t4-07-boundary-keys");

  it("rejects a key directory inside the repository", () => {
    expect(() =>
      assertReleaseKeyDirectoryOutsideRepository(path.join(repository, "server", ".keys"), repository),
    ).toThrow(/must not be inside the repository/i);
  });

  it("rejects the repository root itself", () => {
    expect(() => assertReleaseKeyDirectoryOutsideRepository(repository, repository)).toThrow(
      /must not be inside the repository/i,
    );
  });

  it("allows a dedicated directory outside the repository", () => {
    expect(assertReleaseKeyDirectoryOutsideRepository(external, repository)).toBe(path.resolve(external));
  });

  it("allows a sibling directory whose name starts with the repository prefix", () => {
    const sibling = `${repository}-other`;
    expect(assertReleaseKeyDirectoryOutsideRepository(sibling, repository)).toBe(path.resolve(sibling));
  });
});
