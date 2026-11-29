import { describe, expect, it, vi } from "vitest";
import client from "./client";
import { pingServer } from "./health";

vi.mock("./client", () => ({ default: { get: vi.fn() } }));

describe("pingServer", () => {
  it("chama o health live do Gateway", async () => {
    client.get.mockResolvedValue({ data: "Healthy" });

    await pingServer();

    expect(client.get).toHaveBeenCalledWith("/health/live");
  });
});
