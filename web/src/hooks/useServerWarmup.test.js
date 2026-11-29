import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { pingServer } from "../services/health";
import useServerWarmup from "./useServerWarmup";

vi.mock("../services/health", () => ({ pingServer: vi.fn() }));

describe("useServerWarmup", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("não avisa quando o servidor responde rápido", async () => {
    pingServer.mockResolvedValue();
    const { result } = renderHook(() => useServerWarmup(3000));

    await act(async () => vi.advanceTimersByTimeAsync(5000));

    expect(result.current).toBe(false);
  });

  it("avisa depois do atraso e some quando o servidor responde", async () => {
    let respond;
    pingServer.mockReturnValue(new Promise((resolve) => { respond = resolve; }));
    const { result } = renderHook(() => useServerWarmup(3000));

    await act(async () => vi.advanceTimersByTimeAsync(3000));
    expect(result.current).toBe(true);

    await act(async () => respond());
    expect(result.current).toBe(false);
  });

  it("some o aviso quando o ping falha", async () => {
    let fail;
    pingServer.mockReturnValue(new Promise((_, reject) => { fail = reject; }));
    const { result } = renderHook(() => useServerWarmup(3000));

    await act(async () => vi.advanceTimersByTimeAsync(3000));
    await act(async () => fail(new Error("fora")));

    expect(result.current).toBe(false);
  });
});
