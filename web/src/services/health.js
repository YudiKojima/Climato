import client from "./client";

export const pingServer = async () => {
  await client.get("/health/live");
};
