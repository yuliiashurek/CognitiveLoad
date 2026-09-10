process.env.NODE_TLS_REJECT_UNAUTHORIZED = "0";

const adminBase = process.env.ADMIN_BASE_URL ?? "https://localhost:7073";
const page = await fetch(adminBase);
const html = await page.text();
const verificationToken = html.match(/name="__RequestVerificationToken" type="hidden" value="([^"]+)/)?.[1];
const cookie = page.headers.get("set-cookie")?.split(";", 1)[0];
if (!verificationToken || !cookie) throw new Error("Admin antiforgery bootstrap failed.");

const response = await fetch(`${adminBase}/?handler=CreateDemo`, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded", Cookie: cookie },
    body: new URLSearchParams({
        "Demo.Title": "UI acceptance demo",
        "Demo.Description": "Participant UI end-to-end acceptance",
        "Demo.GazePolicy": process.env.GAZE_POLICY ?? "Disabled",
        "__RequestVerificationToken": verificationToken
    }),
    redirect: "follow"
});
const result = await response.text();
if (!response.ok) throw new Error(`Admin returned HTTP ${response.status}.`);
const link = result.match(/value="(https:\/\/localhost:7016\/join#access=[^"]+)/)?.[1];
if (!link) throw new Error(`Admin did not return a participant link. Validation summary: ${result.match(/notice error[^>]*>(.*?)<\/div>/s)?.[1] ?? "none"}`);
console.log(link.replaceAll("&amp;", "&"));
