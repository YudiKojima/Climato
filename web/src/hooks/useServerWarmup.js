import { useEffect, useState } from "react";
import { pingServer } from "../services/health";

export default function useServerWarmup(delayMs = 3000) {
  const [isWaking, setIsWaking] = useState(false);

  useEffect(() => {
    let active = true;
    const timer = setTimeout(() => {
      if (active) {
        setIsWaking(true);
      }
    }, delayMs);

    pingServer()
      .catch(() => {})
      .finally(() => {
        clearTimeout(timer);
        if (active) {
          setIsWaking(false);
        }
      });

    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [delayMs]);

  return isWaking;
}
