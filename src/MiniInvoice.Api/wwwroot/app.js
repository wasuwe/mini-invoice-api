// Mini Invoice — enterprise demo UI. Plain JS single-page app over the same-origin API.
// Security: everything that comes from the API is inserted with textContent (via h()), never
// innerHTML, because anyone can type names into the public demo.
"use strict";

const API = "api/v1";
const PAGE_SIZE = 20;

// ---------------------------------------------------------------- formatting

const moneyFmt = new Intl.NumberFormat("th-TH", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const compactFmt = new Intl.NumberFormat("th-TH", { notation: "compact", maximumFractionDigits: 1 });
const dateFmt = new Intl.DateTimeFormat("th-TH", { day: "numeric", month: "short", year: "numeric" });
const dateTimeFmt = new Intl.DateTimeFormat("th-TH", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
const monthFmt = new Intl.DateTimeFormat("th-TH", { month: "long", year: "numeric" });
const monthShortFmt = new Intl.DateTimeFormat("th-TH", { month: "short" });

const money = (v) => moneyFmt.format(v ?? 0);
const baht = (v) => `฿${money(v)}`;
// "2026-11-29" is a calendar date: build it in local time so no timezone shifts the day.
const toDate = (iso) => { const [y, m, d] = iso.split("-").map(Number); return new Date(y, m - 1, d); };
const fmtDate = (iso) => (iso ? dateFmt.format(toDate(iso)) : "—");
const fmtDateTime = (iso) => (iso ? dateTimeFmt.format(new Date(iso)) : "—");
const periodDate = (p) => new Date(Number(p.slice(0, 4)), Number(p.slice(4, 6)) - 1, 1);
const fmtPeriod = (p) => monthFmt.format(periodDate(p));
const todayIso = () => new Date(Date.now() + 7 * 3600 * 1000).toISOString().slice(0, 10); // Thai date
const taxIdFmt = (t) => (t?.length === 13 ? `${t[0]}-${t.slice(1, 5)}-${t.slice(5, 10)}-${t.slice(10, 12)}-${t[12]}` : t ?? "");
const branchFmt = (b) => (b === "00000" ? "สำนักงานใหญ่" : `สาขา ${b}`);

const STATUS = { Draft: "ร่าง", Issued: "รอชำระ", Paid: "ชำระแล้ว", Void: "ยกเลิก" };
const ROLE = { Admin: "ผู้ดูแลระบบ", Accountant: "ฝ่ายบัญชี", Sales: "ฝ่ายขาย", Auditor: "ผู้ตรวจสอบ" };
const METHOD = { BankTransfer: "โอนเงิน", Cash: "เงินสด", Cheque: "เช็ค", CreditCard: "บัตรเครดิต" };
const ACTION = {
  DraftCreated: "สร้างใบร่าง", DraftUpdated: "แก้ไขใบร่าง", DraftDeleted: "ลบใบร่าง", Issued: "ออกใบแจ้งหนี้",
  Voided: "ยกเลิกใบแจ้งหนี้", PaymentRecorded: "รับชำระเงิน", CreditNoteIssued: "ออกใบลดหนี้",
  ApprovalRequested: "ส่งคำขออนุมัติ", ApprovalApproved: "อนุมัติคำขอ", ApprovalRejected: "ไม่อนุมัติคำขอ",
};
const APPROVAL_KIND = { VoidInvoice: "ยกเลิกใบแจ้งหนี้", CreditNote: "ออกใบลดหนี้" };
const APPROVAL_STATUS = { Pending: ["Issued", "รออนุมัติ"], Approved: ["Paid", "อนุมัติแล้ว"], Rejected: ["Void", "ไม่อนุมัติ"] };
const approvalPill = (status) => pill(APPROVAL_STATUS[status][0], APPROVAL_STATUS[status][1]);

// Company profile and approval policy, loaded once after sign-in.
let appSettings = { company: null, approvals: { enabled: false, creditNoteLimit: 0 } };
const VAT_MODE = { Exclusive: "ราคายังไม่รวม VAT", Inclusive: "ราคารวม VAT แล้ว" };

// ---------------------------------------------------------------- session & permissions

let session = JSON.parse(sessionStorage.getItem("mi-session") || "null");
const role = () => session?.user?.role;
const can = {
  editDrafts: () => ["Admin", "Accountant", "Sales"].includes(role()),
  manageCustomers: () => ["Admin", "Accountant", "Sales"].includes(role()),
  manageProducts: () => role() === "Admin",
  accounting: () => ["Admin", "Accountant"].includes(role()),
  reports: () => ["Admin", "Accountant", "Auditor"].includes(role()),
  admin: () => role() === "Admin",
};

// ---------------------------------------------------------------- DOM helpers

/** Creates an element. Strings become text nodes; arrays are flattened; null/false are skipped. */
function h(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props ?? {})) {
    if (value === undefined || value === null || value === false) continue;
    if (key === "class") node.className = value;
    else if (key.startsWith("on")) node.addEventListener(key.slice(2), value);
    else if (key in node && typeof value !== "string") node[key] = value;
    else node.setAttribute(key, value === true ? "" : value);
  }
  append(node, children);
  return node;
}

function append(node, children) {
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false) continue;
    node.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return node;
}

const SVG_NS = "http://www.w3.org/2000/svg";
function s(tag, attrs = {}, ...children) {
  const node = document.createElementNS(SVG_NS, tag);
  for (const [k, v] of Object.entries(attrs)) if (v !== undefined && v !== null) node.setAttribute(k, v);
  for (const c of children.flat()) if (c) node.append(c instanceof Node ? c : document.createTextNode(String(c)));
  return node;
}

const ICONS = {
  dashboard: "M3 3h7v9H3zM14 3h7v5h-7zM14 12h7v9h-7zM3 16h7v5H3z",
  invoice: "M6 2h9l5 5v15H6zM14 2v6h6M9 13h8M9 17h8M9 9h3",
  customers: "M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM22 21v-2a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8",
  products: "M21 8l-9-5-9 5 9 5 9-5zM3 8v8l9 5 9-5V8M12 13v8",
  report: "M4 20V10M10 20V4M16 20v-7M22 20H2",
  approve: "M9 11l3 3 8-8M20 12v7a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h9",
  settings: "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z",
  users: "M12 2l8 3v6c0 5-3.5 9-8 11-4.5-2-8-6-8-11V5z",
};
const icon = (name) => s("svg", { viewBox: "0 0 24 24", fill: "none", stroke: "currentColor", "stroke-width": "1.8", "stroke-linecap": "round", "stroke-linejoin": "round", "aria-hidden": "true" }, s("path", { d: ICONS[name] }));

const pill = (status, text) => h("span", { class: `pill pill-${status}` }, text ?? STATUS[status] ?? status);
const isOverdue = (inv) => inv.status === "Issued" && inv.dueDate && inv.dueDate < todayIso() && inv.balance > 0;
const statusPills = (inv) => [pill(inv.status), isOverdue(inv) ? [" ", pill("Overdue", "เกินกำหนด")] : null];

function toast(message, kind = "ok") {
  const node = h("div", { class: `toast ${kind === "error" ? "toast-error" : ""}`, role: kind === "error" ? "alert" : "status" }, message);
  document.getElementById("toasts").append(node);
  setTimeout(() => node.remove(), kind === "error" ? 6000 : 3500);
}

const tooltipEl = () => document.getElementById("tooltip");
function showTip(event, text) {
  const tip = tooltipEl();
  tip.textContent = text;
  tip.hidden = false;
  tip.style.left = `${event.clientX + 12}px`;
  tip.style.top = `${event.clientY - 36}px`;
}
const hideTip = () => { tooltipEl().hidden = true; };

// ---------------------------------------------------------------- API

class ApiError extends Error {
  constructor(message, status, correlationId) { super(message); this.status = status; this.correlationId = correlationId; }
}

// Server messages are English and may contain ids; map the common ones to plain Thai.
/** The API answers in English for integrators; the UI shows the common validation messages in Thai. */
const VALIDATION_TH = [
  [/valid 13-digit Thai tax ID/i, () => "เลขประจำตัวผู้เสียภาษีไม่ถูกต้อง (ต้องเป็นตัวเลข 13 หลักที่ถูกต้องตามหลักตรวจสอบ)"],
  [/Branch Code' must be 5 digits/i, () => "รหัสสาขาต้องเป็นตัวเลข 5 หลัก (00000 = สำนักงานใหญ่)"],
  [/exceeds what can still be credited \((\d+(?:\.\d+)?)\)/i, (m) => `จำนวนเงินเกินยอดที่ยังลดหนี้ได้ (${baht(Number(m[1]))})`],
  [/exceeds the outstanding balance of (\d+(?:\.\d+)?)/i, (m) => `จำนวนเงินเกินยอดค้างชำระ (${baht(Number(m[1]))})`],
  [/Due date is before/i, () => "วันครบกำหนดอยู่ก่อนวันออกใบ กรุณาแก้ไขใบร่างก่อน"],
  [/reason is required to reject/i, () => "กรุณาระบุเหตุผล"],
  [/Sku' may contain only/i, () => "รหัสสินค้าใช้ได้เฉพาะตัวอักษรอังกฤษ ตัวเลข จุด ขีดล่าง และขีดกลาง"],
  [/required when no product/i, () => "กรุณาระบุรายละเอียด หน่วย และราคา เมื่อไม่ได้เลือกสินค้า"],
  [/could not be converted|JSON|is not valid/i, () => "รูปแบบข้อมูลไม่ถูกต้อง กรุณาตรวจสอบตัวเลขและวันที่"],
  [/must not be empty|is required/i, () => "กรุณากรอกข้อมูลที่จำเป็นให้ครบ"],
  [/must be greater than '0'/i, () => "จำนวนต้องมากกว่า 0"],
  [/already exists|already used/i, () => "ข้อมูลนี้มีอยู่ในระบบแล้ว"],
];
function thaiValidation(message) {
  for (const [re, text] of VALIDATION_TH) {
    const m = re.exec(message);
    if (m) return text(m);
  }
  return message;
}

/** Sample data and background jobs act as "system"; show that in Thai. */
const who = (name) => (!name || name === "system" ? "ระบบ" : name);

function friendlyMessage(status, problem) {
  if (status === 404) return "ไม่พบข้อมูลที่ต้องการ อาจถูกลบไปแล้วหรือลิงก์ไม่ถูกต้อง";
  if (status === 409) {
    const detail = problem?.detail ?? "";
    if (problem?.approvalRequired) return "รายการนี้ต้องได้รับอนุมัติก่อน กรุณาส่งคำขออนุมัติ";
    if (/already waiting for approval/i.test(detail)) return "มีคำขออนุมัติเรื่องนี้ของใบนี้รออยู่แล้ว ดูได้ที่หน้ารออนุมัติ";
    if (/request was already/i.test(detail)) return "คำขอนี้ถูกพิจารณาไปแล้ว กรุณาโหลดหน้าใหม่";
    if (/credit notes need an issued/i.test(detail)) return "ออกใบลดหนี้ได้เฉพาะใบที่ออกแล้วเท่านั้น";
    if (/changed by someone else/i.test(detail)) return "ข้อมูลนี้เพิ่งถูกแก้ไขโดยผู้ใช้อื่น กรุณาโหลดหน้าใหม่แล้วลองอีกครั้ง";
    if (/already exists/i.test(detail)) return "ข้อมูลนี้มีอยู่ในระบบแล้ว";
    if (/used by invoices|referenced/i.test(detail)) return "ข้อมูลนี้ถูกใช้ในใบแจ้งหนี้แล้วจึงลบไม่ได้ ให้ปิดใช้งานแทน";
    if (/only drafts/i.test(detail)) return "ทำรายการนี้ได้เฉพาะใบร่างเท่านั้น";
    if (/has payments/i.test(detail)) return "ใบนี้มีการรับชำระแล้ว จึงยกเลิกไม่ได้ ให้ออกใบลดหนี้แทน";
    if (/has credit notes/i.test(detail)) return "ใบนี้มีใบลดหนี้แล้ว จึงยกเลิกไม่ได้";
    if (/fully paid/i.test(detail)) return "ใบนี้ชำระครบแล้ว";
    if (/cannot be voided/i.test(detail)) return "ใบนี้อยู่ในสถานะที่ยกเลิกไม่ได้แล้ว";
    return "ไม่สามารถทำรายการได้ เนื่องจากสถานะของเอกสารไม่อนุญาต";
  }
  if (status === 422) return "คำขอนี้ถูกส่งไปแล้วด้วยข้อมูลที่ต่างกัน กรุณาปิดหน้าต่างแล้วทำรายการใหม่";
  if (status >= 500) return "ระบบขัดข้องชั่วคราว กรุณาลองใหม่อีกครั้ง";
  return null;
}

async function api(path, { method = "GET", body, headers = {}, raw = false } = {}) {
  const response = await fetch(`${API}/${path}`, {
    method,
    headers: {
      ...(body !== undefined ? { "Content-Type": "application/json" } : {}),
      ...(session ? { Authorization: `Bearer ${session.accessToken}` } : {}),
      ...headers,
    },
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });

  if (response.status === 401 && !path.startsWith("auth/")) {
    signOut("เซสชันหมดอายุ กรุณาเข้าสู่ระบบอีกครั้ง");
    throw new ApiError("ต้องเข้าสู่ระบบ");
  }

  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    if (response.status === 403 && /approve their own/i.test(problem?.detail ?? "")) throw new ApiError("ผู้ขออนุมัติไม่สามารถอนุมัติคำขอของตัวเองได้ ต้องให้ผู้อนุมัติคนอื่นพิจารณา", 403);
    if (response.status === 403) throw new ApiError(`บทบาท${ROLE[role()] ?? ""}ไม่มีสิทธิ์ทำรายการนี้`);
    if (response.status === 429) throw new ApiError("มีการเรียกใช้งานถี่เกินไป กรุณารอสักครู่");
    let fieldMessages = problem?.errors ? [...new Set(Object.values(problem.errors).flat().map(thaiValidation))] : [];
    // A body that cannot be read also reports "field is required"; the format message alone says it better.
    if (fieldMessages.some((m) => m.startsWith("รูปแบบข้อมูล"))) fieldMessages = fieldMessages.filter((m) => m.startsWith("รูปแบบข้อมูล"));
    const fieldErrors = fieldMessages.join(" ");
    const reference = response.headers.get("X-Correlation-Id");
    const message = fieldErrors || friendlyMessage(response.status, problem) || problem?.detail || "ไม่สามารถทำรายการได้";
    // Server faults show the reference so the user can quote it to support.
    throw new ApiError(response.status >= 500 && reference ? `${message} (รหัสอ้างอิง ${reference})` : message, response.status, reference);
  }

  if (raw) return response;
  return response.status === 204 ? null : response.json();
}

/** Downloads a file from an authenticated endpoint (the browser cannot add the bearer token to a link). */
async function download(path, fallbackName) {
  const response = await api(path, { raw: true });
  const name = /filename="?([^";]+)"?/.exec(response.headers.get("Content-Disposition") ?? "")?.[1] ?? fallbackName;
  const url = URL.createObjectURL(await response.blob());
  const a = h("a", { href: url, download: name });
  document.body.append(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 30_000);
}

async function openPdf(invoiceId, name) {
  try {
    const response = await api(`invoices/${invoiceId}/pdf`, { raw: true });
    const url = URL.createObjectURL(await response.blob());
    const win = window.open(url, "_blank");
    if (!win) await download(`invoices/${invoiceId}/pdf`, name); // pop-up blocked: download instead
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  } catch (e) {
    toast(e.message, "error");
  }
}

// ---------------------------------------------------------------- modal forms

/**
 * Opens a form dialog. `submit(values)` runs on save; throwing shows the message in the dialog.
 * Returns when the dialog closes.
 */
function openForm({ title, body, submitText = "บันทึก", danger = false, submit }) {
  const modal = document.getElementById("modal");
  const error = h("p", { class: "form-error", role: "alert" });
  const save = h("button", { type: "submit", class: `btn ${danger ? "btn-danger" : "btn-primary"}` }, submitText);
  const form = h("form", { novalidate: false },
    h("div", { class: "dialog-head" }, h("h3", {}, title),
      h("button", { type: "button", class: "btn btn-ghost btn-sm", "aria-label": "ปิด", onclick: () => modal.close() }, "✕")),
    h("div", { class: "dialog-body" }, body, error),
    h("div", { class: "dialog-foot" },
      h("button", { type: "button", class: "btn", onclick: () => modal.close() }, "ยกเลิก"), save));

  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    save.disabled = true;
    error.textContent = "";
    try {
      await submit(form);
      modal.close();
    } catch (e) {
      error.textContent = e.message;
    } finally {
      save.disabled = false;
    }
  });

  modal.replaceChildren(form);
  modal.showModal();
  form.querySelector("input, select, textarea")?.focus();
  return new Promise((resolve) => modal.addEventListener("close", resolve, { once: true }));
}

const field = (label, control, hint) => h("label", { class: "field" }, label, control, hint ? h("span", { class: "small muted" }, hint) : null);
const input = (props) => h("input", { class: "input", ...props });
const select = (props, options) => h("select", { class: "input", ...props },
  options.map(([value, text]) => h("option", { value, selected: String(value) === String(props.value ?? "") ? true : null }, text)));

// ---------------------------------------------------------------- layout

const NAV = [
  { group: "ภาพรวม" },
  { route: "#/dashboard", label: "แดชบอร์ด", icon: "dashboard" },
  { group: "การขาย" },
  { route: "#/invoices", label: "ใบแจ้งหนี้", icon: "invoice" },
  { route: "#/customers", label: "ลูกค้า", icon: "customers" },
  { route: "#/products", label: "สินค้าและบริการ", icon: "products" },
  { group: "บัญชี", when: () => can.reports() },
  { route: "#/reports/sales-tax", label: "รายงานภาษีขาย", icon: "report", when: () => can.reports() },
  { route: "#/approvals", label: "รออนุมัติ", icon: "approve", badge: "approvals", when: () => can.accounting() || role() === "Auditor" },
  { group: "ระบบ", when: () => can.admin() },
  { route: "#/users", label: "ผู้ใช้งาน", icon: "users", when: () => can.admin() },
  { route: "#/settings", label: "ตั้งค่าบริษัท", icon: "settings", when: () => can.admin() },
];
let pendingApprovals = 0;

function renderNav(current) {
  document.getElementById("nav").replaceChildren(...NAV.filter((i) => !i.when || i.when()).map((item) =>
    item.group
      ? h("div", { class: "nav-label" }, item.group)
      : h("a", { href: item.route, "aria-current": current.startsWith(item.route) ? "page" : null }, icon(item.icon), item.label,
        item.badge === "approvals" && pendingApprovals > 0 ? h("span", { class: "nav-badge", "aria-label": `${pendingApprovals} รายการรออนุมัติ` }, pendingApprovals) : null)));
}

async function refreshPendingCount() {
  if (!(can.accounting() || role() === "Auditor")) return;
  try {
    pendingApprovals = (await api("approvals?status=Pending&pageSize=1")).totalCount;
    renderNav(location.hash || "#/dashboard");
  } catch { /* the badge is a convenience; ignore failures */ }
}

function setCrumbs(...items) {
  const nodes = [];
  items.forEach(([text, href], i) => {
    if (i) nodes.push(h("span", { "aria-hidden": "true" }, "/"));
    nodes.push(href ? h("a", { href }, text) : h("span", {}, text));
  });
  document.getElementById("crumbs").replaceChildren(...nodes);
}

const pageHead = (title, sub, ...actions) =>
  h("div", { class: "page-head" },
    h("div", {}, h("h1", { class: "page-title" }, title), sub ? h("p", { class: "page-sub" }, sub) : null),
    h("div", { class: "actions" }, actions));

const card = (title, right, ...body) =>
  h("section", { class: "card" },
    title ? h("div", { class: "card-head" }, h("h2", { class: "card-title" }, title), right ?? null) : null,
    body);

function pager(page, onPage) {
  const from = page.totalCount === 0 ? 0 : (page.page - 1) * page.pageSize + 1;
  const to = Math.min(page.page * page.pageSize, page.totalCount);
  return h("div", { class: "pager" },
    h("span", {}, `แสดง ${from}–${to} จาก ${page.totalCount} รายการ`),
    h("div", { class: "actions" },
      h("button", { type: "button", class: "btn btn-sm", disabled: page.page <= 1 ? true : null, onclick: () => onPage(page.page - 1) }, "‹ ก่อนหน้า"),
      h("button", { type: "button", class: "btn btn-sm", disabled: page.page >= page.totalPages ? true : null, onclick: () => onPage(page.page + 1) }, "ถัดไป ›")));
}

/** A table whose rows open a link (mouse or keyboard). */
function table(columns, rows, { onRow, empty = "ไม่พบข้อมูล", className = "" } = {}) {
  if (!rows.length) return h("div", { class: "empty" }, empty);
  return h("div", { class: `table-wrap ${className}`.trim() }, h("table", {},
    h("thead", {}, h("tr", {}, columns.map((c) => h("th", { class: c.num ? "num" : null }, c.title)))),
    h("tbody", {}, rows.map((row) => h("tr", onRow ? {
      class: "clickable", tabindex: "0",
      onclick: () => onRow(row),
      onkeydown: (e) => { if (e.key === "Enter") onRow(row); },
    } : {}, columns.map((c) => h("td", { class: c.num ? "num" : c.nowrap ? "nowrap" : null }, c.cell(row))))))));
}

// ---------------------------------------------------------------- router

const view = () => document.getElementById("view");
let renderToken = 0;

const ROUTES = [
  [/^#\/dashboard$/, viewDashboard],
  [/^#\/invoices$/, viewInvoices],
  [/^#\/invoices\/([0-9a-f-]{36})$/, viewInvoice],
  [/^#\/customers$/, viewCustomers],
  [/^#\/customers\/([0-9a-f-]{36})$/, viewCustomer],
  [/^#\/products$/, viewProducts],
  [/^#\/reports\/sales-tax$/, viewSalesTax],
  [/^#\/users$/, viewUsers],
  [/^#\/approvals$/, viewApprovals],
  [/^#\/settings$/, viewSettings],
];

async function route() {
  if (!session) return;
  const hash = location.hash || "#/dashboard";
  const match = ROUTES.map(([re, fn]) => [re.exec(hash), fn]).find(([m]) => m);
  if (!match) { location.hash = "#/dashboard"; return; }

  setNavOpen(false);
  renderNav(hash);
  const token = ++renderToken;
  view().replaceChildren(h("div", { class: "loading" }, "กำลังโหลด…"));
  try {
    const content = await match[1](...match[0].slice(1));
    if (token === renderToken) {
      view().replaceChildren(content);
      view().focus({ preventScroll: true });
      window.scrollTo(0, 0);
    }
  } catch (e) {
    if (token === renderToken) view().replaceChildren(errorPage(e, hash));
  }
}

/** Full-page error state with a way forward, instead of a raw message. */
function errorPage(error, hash) {
  const section = hash.split("/")[1] ?? "dashboard";
  const back = { invoices: ["กลับไปหน้าใบแจ้งหนี้", "#/invoices"], customers: ["กลับไปหน้าลูกค้า", "#/customers"] }[section]
    ?? ["กลับไปหน้าภาพรวม", "#/dashboard"];
  const notFound = error.status === 404;
  return h("div", { class: "card state" },
    h("div", { class: "state-icon", "aria-hidden": "true" }, notFound ? "?" : "!"),
    h("h1", { class: "state-title" }, notFound ? "ไม่พบข้อมูล" : "โหลดข้อมูลไม่สำเร็จ"),
    h("p", { class: "muted" }, error.message),
    error.correlationId ? h("p", { class: "small muted" }, `รหัสอ้างอิง: ${error.correlationId}`) : null,
    h("div", { class: "actions" },
      h("a", { class: "btn btn-primary", href: back[1] }, back[0]),
      notFound ? null : h("button", { type: "button", class: "btn", onclick: () => route() }, "ลองอีกครั้ง")));
}

const go = (hash) => { if (location.hash === hash) route(); else location.hash = hash; };

// ---------------------------------------------------------------- dashboard

async function viewDashboard() {
  setCrumbs(["แดชบอร์ด"]);
  const [d, recent] = await Promise.all([api("dashboard"), api("invoices?pageSize=6")]);

  const change = d.salesLastMonth.amount > 0
    ? ((d.salesThisMonth.amount - d.salesLastMonth.amount) / d.salesLastMonth.amount) * 100 : null;
  const delta = change === null ? h("span", {}, "ไม่มีข้อมูลเดือนก่อน")
    : h("span", { class: change >= 0 ? "delta-up" : "delta-down" }, `${change >= 0 ? "▲" : "▼"} ${Math.abs(change).toFixed(1)}%`, h("span", { class: "muted" }, " เทียบเดือนก่อน"));

  const kpi = (label, value, foot) => h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, label), h("div", { class: "kpi-value" }, value), h("div", { class: "kpi-foot" }, foot));

  return h("div", {},
    pageHead("ภาพรวม", `ข้อมูล ณ วันที่ ${fmtDate(d.asOf)}`,
      can.editDrafts() ? h("button", { type: "button", class: "btn btn-primary", onclick: () => draftForm() }, "+ สร้างใบแจ้งหนี้") : null),
    h("div", { class: "kpis" },
      kpi(`ยอดขาย ${fmtPeriod(d.period)}`, baht(d.salesThisMonth.amount), [`${d.salesThisMonth.count} ใบ · `, delta]),
      kpi("ลูกหนี้คงค้าง", baht(d.outstanding.amount), `${d.outstanding.count} ใบรอชำระ`),
      kpi("เกินกำหนดชำระ", baht(d.overdue.amount), d.overdue.count ? h("span", { class: "delta-down" }, `${d.overdue.count} ใบเกินกำหนด`) : "ไม่มีใบเกินกำหนด"),
      kpi("ใบร่างรอดำเนินการ", `${d.drafts}`, "ยังไม่ออกเลขที่เอกสาร")),
    h("div", { class: "dash-grid" },
      card("ยอดขาย 6 เดือนล่าสุด", h("span", { class: "small muted" }, "รวม VAT ไม่รวมใบที่ยกเลิก"), h("div", { class: "card-body" }, salesChart(d.monthlySales))),
      card("อายุลูกหนี้", h("span", { class: "small muted" }, "นับจากวันครบกำหนด"), h("div", { class: "card-body" }, agingList(d.aging)))),
    h("div", { class: "dash-grid" },
      card("ใบแจ้งหนี้ล่าสุด", h("a", { href: "#/invoices", class: "small" }, "ดูทั้งหมด →"), invoiceTable(recent.items, compactInvoiceColumns)),
      card("ลูกค้าที่มียอดค้างสูงสุด", null, table([
        { title: "ลูกค้า", cell: (c) => [c.customerName, h("span", { class: "sub" }, `${c.openInvoices} ใบรอชำระ`)] },
        { title: "คงค้าง", num: true, cell: (c) => money(c.balance) },
      ], d.topBalances, { onRow: (c) => go(`#/customers/${c.customerId}`), empty: "ไม่มียอดค้างชำระ" }))));
}

/** Single-series bar chart (SVG): rounded data-ends on the baseline, hover tooltip, last bar labeled. */
function salesChart(months) {
  const box = h("div", { class: "chart-box" });
  let drawnAt = 0;
  const observer = new ResizeObserver(() => {
    if (!box.isConnected) return observer.disconnect();
    const width = Math.round(box.clientWidth);
    if (width && width !== drawnAt) {
      drawnAt = width;
      box.replaceChildren(drawSalesChart(months, width));
    }
  });
  observer.observe(box);
  return box;
}

function drawSalesChart(months, W) {
  const H = W < 480 ? 200 : 240, left = 48, right = 8, top = 22, bottom = 28;
  const max = Math.max(...months.map((m) => m.total), 1);
  const step = niceStep(max / 5), nice = Math.ceil(max / step) * step, ticks = Math.round(nice / step);
  const plotW = W - left - right, plotH = H - top - bottom;
  const slot = plotW / months.length, barW = Math.min(44, slot * 0.5);
  const y = (v) => top + plotH - (v / nice) * plotH;

  const svg = s("svg", { class: "chart", viewBox: `0 0 ${W} ${H}`, width: W, height: H, role: "img", "aria-label": "กราฟยอดขาย 6 เดือนล่าสุด" });
  for (let i = 0; i <= ticks; i++) {
    const v = step * i, yy = y(v);
    svg.append(s("line", { class: i === 0 ? "baseline" : "gridline", x1: left, x2: W - right, y1: yy, y2: yy }));
    svg.append(s("text", { class: "tick", x: left - 8, y: yy + 4, "text-anchor": "end" }, compactFmt.format(v)));
  }
  months.forEach((m, i) => {
    const cx = left + slot * i + slot / 2, x = cx - barW / 2, h0 = top + plotH, yTop = y(m.total);
    const r = Math.min(4, (h0 - yTop) / 2);
    const bar = s("path", { class: "bar", d: m.total > 0 ? `M${x},${h0} V${yTop + r} Q${x},${yTop} ${x + r},${yTop} H${x + barW - r} Q${x + barW},${yTop} ${x + barW},${yTop + r} V${h0} Z` : "" });
    const label = `${fmtPeriod(m.period)} · ${baht(m.total)} · ${m.count} ใบ`;
    const hit = s("rect", { class: "hit", x: left + slot * i, y: top, width: slot, height: plotH, tabindex: "0", "aria-label": label });
    hit.addEventListener("mousemove", (e) => { bar.classList.add("active"); showTip(e, label); });
    hit.addEventListener("mouseleave", () => { bar.classList.remove("active"); hideTip(); });
    svg.append(bar, hit, s("text", { class: "tick", x: cx, y: H - 8, "text-anchor": "middle" }, monthShortFmt.format(periodDate(m.period))));
    if (i === months.length - 1 && m.total > 0) svg.append(s("text", { class: "value", x: cx, y: yTop - 6, "text-anchor": "middle" }, compactFmt.format(m.total)));
  });
  return svg;
}

/** A round tick step (1, 2, 2.5 or 5 x 10^n) at least v, so the axis reads 0, 50K, 100K ... */
function niceStep(v) {
  const p = 10 ** Math.floor(Math.log10(v));
  return [1, 2, 2.5, 5, 10].map((m) => m * p).find((n) => n >= v) ?? v;
}


function agingList(buckets) {
  const max = Math.max(...buckets.map((b) => b.amount), 1);
  return h("div", { class: "barlist" }, buckets.map((b) =>
    h("div", { class: `barlist-row ${b.key !== "current" ? "overdue" : ""}`, title: `${b.label}: ${baht(b.amount)} (${b.count} ใบ)` },
      h("span", {}, b.label),
      h("div", { class: "barlist-track" }, h("div", { class: "barlist-fill", style: `width:${b.amount ? Math.max(2, (b.amount / max) * 100) : 0}%` })),
      h("span", { class: "num" }, money(b.amount), h("span", { class: "sub" }, `${b.count} ใบ`)))));
}

// ---------------------------------------------------------------- invoices

const invoiceColumns = [
  { title: "เลขที่", cell: (i) => i.documentNumber ? h("span", { class: "doc-no" }, i.documentNumber) : h("span", { class: "muted" }, "ใบร่าง") },
  { title: "ลูกค้า", cell: (i) => i.customerName },
  { title: "วันที่ออก", nowrap: true, cell: (i) => fmtDate(i.issueDate) },
  { title: "ครบกำหนด", nowrap: true, cell: (i) => fmtDate(i.dueDate) },
  { title: "สถานะ", cell: statusPills },
  { title: "ยอดรวม", num: true, cell: (i) => money(i.total) },
  { title: "คงค้าง", num: true, cell: (i) => (i.status === "Issued" ? money(i.balance) : "—") },
];
const invoiceTable = (items, columns = invoiceColumns) => table(columns, items, { onRow: (i) => go(`#/invoices/${i.id}`), empty: "ยังไม่มีใบแจ้งหนี้" });
// Narrow cards (dashboard) show the essentials only.
const compactInvoiceColumns = [
  { title: "เลขที่", cell: (i) => [i.documentNumber ? h("span", { class: "doc-no" }, i.documentNumber) : h("span", { class: "muted" }, "ใบร่าง"), h("span", { class: "sub" }, fmtDate(i.issueDate ?? i.createdAt?.slice(0, 10)))] },
  { title: "ลูกค้า", cell: (i) => i.customerName },
  { title: "สถานะ", cell: statusPills },
  { title: "ยอดรวม", num: true, cell: (i) => money(i.total) },
];

const invoiceFilter = { status: "", search: "", page: 1 };

async function viewInvoices() {
  setCrumbs(["ใบแจ้งหนี้"]);
  const holder = h("div");
  const search = input({ type: "search", placeholder: "ค้นหาชื่อลูกค้าหรือเลขที่เอกสาร", value: invoiceFilter.search, "aria-label": "ค้นหา" });
  const tabs = [["", "ทั้งหมด"], ["Draft", "ร่าง"], ["Issued", "รอชำระ"], ["Paid", "ชำระแล้ว"], ["Void", "ยกเลิก"]];

  async function load() {
    const q = new URLSearchParams({ page: invoiceFilter.page, pageSize: PAGE_SIZE });
    if (invoiceFilter.status) q.set("status", invoiceFilter.status);
    if (invoiceFilter.search) q.set("search", invoiceFilter.search);
    const page = await api(`invoices?${q}`);
    holder.replaceChildren(invoiceTable(page.items), pager(page, (p) => { invoiceFilter.page = p; load(); }));
  }

  let timer;
  search.addEventListener("input", () => { clearTimeout(timer); timer = setTimeout(() => { invoiceFilter.search = search.value.trim(); invoiceFilter.page = 1; load(); }, 250); });
  const tabBar = h("div", { class: "tabs", role: "tablist" }, tabs.map(([value, text]) => h("button", {
    type: "button", class: "tab", role: "tab", "aria-selected": String(invoiceFilter.status === value),
    onclick: (e) => {
      invoiceFilter.status = value; invoiceFilter.page = 1;
      tabBar.querySelectorAll(".tab").forEach((t) => t.setAttribute("aria-selected", String(t === e.currentTarget)));
      load();
    },
  }, text)));

  await load();
  return h("div", {},
    pageHead("ใบแจ้งหนี้ / ใบกำกับภาษี", "ออกเลขที่เอกสารเมื่อออกใบ ใบร่างแก้ไขได้จนกว่าจะออก",
      can.editDrafts() ? h("button", { type: "button", class: "btn btn-primary", onclick: () => draftForm() }, "+ สร้างใบแจ้งหนี้") : null),
    card(null, null, h("div", { class: "toolbar" }, tabBar, h("div", { class: "spacer" }), search), holder));
}

async function viewInvoice(id) {
  const [inv, audit, payments, credits, pending] = await Promise.all([
    api(`invoices/${id}`), api(`invoices/${id}/audit?pageSize=100`), api(`invoices/${id}/payments?pageSize=100`), api(`invoices/${id}/credit-notes?pageSize=100`),
    api(`approvals?invoiceId=${id}&status=Pending&pageSize=20`),
  ]);
  const pendingVoid = pending.items.some((a) => a.kind === "VoidInvoice");
  const title = inv.documentNumber ?? "ใบร่าง";
  setCrumbs(["ใบแจ้งหนี้", "#/invoices"], [title]);

  const actions = [h("button", { type: "button", class: "btn", onclick: () => openPdf(inv.id, `${title}.pdf`) }, "ดาวน์โหลด PDF")];
  if (inv.status === "Draft" && can.editDrafts()) {
    actions.push(
      h("button", { type: "button", class: "btn btn-danger", onclick: () => deleteDraft(inv) }, "ลบใบร่าง"),
      h("button", { type: "button", class: "btn", onclick: () => draftForm(inv) }, "แก้ไข"));
  }
  if (inv.status === "Draft" && can.accounting()) {
    actions.push(h("button", { type: "button", class: "btn btn-primary", onclick: () => issue(inv) }, "ออกใบแจ้งหนี้"));
  }
  if (["Issued", "Paid"].includes(inv.status) && can.accounting()) {
    if (inv.status === "Issued" && inv.amountPaid === 0 && inv.creditedAmount === 0 && !pendingVoid) {
      actions.push(h("button", { type: "button", class: "btn btn-danger", onclick: () => voidForm(inv) },
        appSettings.approvals.enabled ? "ขออนุมัติยกเลิก" : "ยกเลิกใบ"));
    }
    if (inv.creditedAmount < inv.total) actions.push(h("button", { type: "button", class: "btn", onclick: () => creditForm(inv) }, "ออกใบลดหนี้"));
    if (inv.status === "Issued") actions.push(h("button", { type: "button", class: "btn btn-primary", onclick: () => paymentForm(inv) }, "รับชำระเงิน"));
  }

  const c = inv.customer;
  const doc = h("article", { class: "card doc" },
    h("div", { class: "doc-top" },
      h("div", {}, h("div", { class: "doc-title" }, "ใบแจ้งหนี้ / ใบกำกับภาษี"), h("div", { class: "muted small" }, VAT_MODE[inv.vatMode])),
      h("dl", { class: "meta" },
        h("dt", {}, "เลขที่"), h("dd", {}, inv.documentNumber ?? "— ยังไม่ออก —"),
        h("dt", {}, "วันที่"), h("dd", {}, fmtDate(inv.issueDate)),
        h("dt", {}, "ครบกำหนด"), h("dd", {}, fmtDate(inv.dueDate)))),
    h("div", { class: "party" },
      h("div", {}, h("h4", {}, "ลูกค้า"), h("div", {}, h("a", { href: `#/customers/${c.id}` }, h("strong", {}, c.name))),
        c.address ? h("div", { class: "muted" }, c.address) : null,
        h("div", { class: "muted small" }, `เลขประจำตัวผู้เสียภาษี ${taxIdFmt(c.taxId)} · ${branchFmt(c.branchCode)}`)),
      h("div", {}, h("h4", {}, "เงื่อนไข"),
        h("div", {}, `VAT ${inv.vatRate}% · ${VAT_MODE[inv.vatMode]}`),
        h("div", {}, inv.withholdingTaxRate > 0 ? `หักภาษี ณ ที่จ่าย ${inv.withholdingTaxRate}%` : "ไม่มีภาษีหัก ณ ที่จ่าย"),
        inv.notes ? h("div", { class: "muted" }, `หมายเหตุ: ${inv.notes}`) : null)),
    table([
      { title: "#", cell: (l) => l.lineNumber },
      { title: "รายการ", cell: (l) => [l.description, h("span", { class: "sub only-narrow" },
        `${l.quantity} ${l.unit} × ${money(l.unitPrice)}${l.discount ? ` · ส่วนลด ${money(l.discount)}` : ""}`)] },
      { title: "จำนวน", num: true, cell: (l) => `${l.quantity} ${l.unit}` },
      { title: "ราคาต่อหน่วย", num: true, cell: (l) => money(l.unitPrice) },
      { title: "ส่วนลด", num: true, cell: (l) => (l.discount ? money(l.discount) : "—") },
      { title: "จำนวนเงิน", num: true, cell: (l) => money(l.amount) },
    ], inv.lines, { className: "doc-lines" }),
    h("div", { class: "totals" },
      h("span", {}, "รวมเป็นเงิน"), h("span", { class: "num" }, money(inv.subtotal)),
      inv.vatMode === "Inclusive" ? [h("span", {}, "มูลค่าก่อนภาษี"), h("span", { class: "num" }, money(inv.vatableAmount))] : null,
      h("span", {}, `ภาษีมูลค่าเพิ่ม ${inv.vatRate}%`), h("span", { class: "num" }, money(inv.vatAmount)),
      h("span", { class: "grand" }, "จำนวนเงินรวมทั้งสิ้น"), h("span", { class: "grand num" }, money(inv.total)),
      inv.withholdingTaxAmount > 0 ? [
        h("span", {}, `หักภาษี ณ ที่จ่าย ${inv.withholdingTaxRate}%`), h("span", { class: "num" }, `-${money(inv.withholdingTaxAmount)}`),
        h("span", { class: "grand" }, "ยอดชำระสุทธิ"), h("span", { class: "grand num" }, money(inv.amountDue))] : null),
    h("div", { class: "words" }, `(${inv.totalInWords})`));

  const side = h("aside", { class: "side" },
    card("สรุปยอด", null, h("div", { class: "card-body" },
      h("div", { class: "kv" }, h("span", { class: "muted" }, "ยอดชำระสุทธิ"), h("span", { class: "num" }, money(inv.amountDue))),
      h("div", { class: "kv" }, h("span", { class: "muted" }, "รับชำระแล้ว"), h("span", { class: "num" }, money(inv.amountPaid))),
      inv.creditedAmount ? h("div", { class: "kv" }, h("span", { class: "muted" }, "ลดหนี้แล้ว"), h("span", { class: "num" }, money(inv.creditedAmount))) : null,
      h("div", { class: "kv" }, h("strong", {}, inv.balance < 0 ? "ต้องคืนเงินลูกค้า" : "คงค้าง"), h("strong", { class: "num" }, money(Math.abs(inv.balance)))))),
    payments.items.length ? card("การรับชำระ", null, table([
      { title: "ใบเสร็จ", cell: (p) => [h("span", { class: "doc-no" }, p.receiptNumber), h("span", { class: "sub" }, `${fmtDate(p.paidOn)} · ${METHOD[p.method] ?? p.method}`)] },
      { title: "จำนวน", num: true, cell: (p) => money(p.amount) },
    ], payments.items)) : null,
    credits.items.length ? card("ใบลดหนี้", null, table([
      { title: "เลขที่", cell: (n) => [h("span", { class: "doc-no" }, n.documentNumber), h("span", { class: "sub" }, `${fmtDate(n.issueDate)} · ${n.reason}`)] },
      { title: "จำนวน", num: true, cell: (n) => money(n.amount) },
    ], credits.items)) : null,
    card("ประวัติการดำเนินการ", null, h("div", { class: "card-body" }, h("ul", { class: "timeline" }, audit.items.slice().reverse().map((a) =>
      h("li", {}, h("div", {}, h("strong", {}, ACTION[a.action] ?? a.action), h("div", { class: "when" }, `${who(a.actor)} · ${fmtDateTime(a.at)}`))))))));

  return h("div", {},
    pageHead([title, " ", statusPills(inv)], c.name, actions),
    inv.status === "Void" ? h("div", { class: "banner banner-bad" }, `ยกเลิกเมื่อ ${fmtDateTime(inv.voidedAt)} · เหตุผล: ${inv.voidReason}`) : null,
    pending.items.map((a) => h("div", { class: "banner banner-warn" },
      h("strong", {}, `รออนุมัติ: ${APPROVAL_KIND[a.kind]}${a.amount ? ` ${baht(a.amount)}` : ""}`),
      ` · ขอโดย ${who(a.requestedByName)} เมื่อ ${fmtDateTime(a.requestedAt)} · ${a.reason} `,
      h("a", { href: "#/approvals" }, "ไปที่คิวอนุมัติ →"))),
    isOverdue(inv) ? h("div", { class: "banner banner-bad" }, `เกินกำหนดชำระตั้งแต่ ${fmtDate(inv.dueDate)} · คงค้าง ${baht(inv.balance)}`) : null,
    inv.status === "Draft" ? h("div", { class: "banner banner-info" }, "ใบร่างยังไม่ใช่ใบกำกับภาษี เลขที่เอกสารจะถูกกำหนดเมื่อฝ่ายบัญชีออกใบ") : null,
    h("div", { class: "doc-layout" }, doc, side));
}

async function issue(inv) {
  try {
    const issued = await api(`invoices/${inv.id}/issue`, { method: "POST" });
    toast(`ออกใบแจ้งหนี้ ${issued.documentNumber} แล้ว`);
    route();
  } catch (e) { toast(e.message, "error"); }
}

async function deleteDraft(inv) {
  await openForm({
    title: "ลบใบร่าง", submitText: "ลบใบร่าง", danger: true,
    body: h("p", {}, `ลบใบร่างของ ${inv.customer.name} ยอด ${baht(inv.total)} ใช่หรือไม่ การลบไม่สามารถย้อนกลับได้`),
    submit: async () => {
      await api(`invoices/${inv.id}`, { method: "DELETE" });
      toast("ลบใบร่างแล้ว");
      go("#/invoices");
    },
  });
}

async function draftForm(existing) {
  const [customers, productPage] = await Promise.all([api("customers?pageSize=100"), api("products?pageSize=100")]);
  const activeCustomers = customers.items.filter((c) => c.isActive || c.id === existing?.customer.id);
  const products = productPage.items.filter((p) => p.isActive);
  if (!activeCustomers.length || !products.length) { toast("ต้องมีลูกค้าและสินค้าก่อนสร้างใบแจ้งหนี้", "error"); return; }

  const lines = h("div", { style: "display:grid;gap:8px" });
  const productOptions = (selected) => products.map((p) => [p.id, `${p.sku} · ${p.name}`]).concat(selected && !products.some((p) => p.id === selected) ? [[selected, "(สินค้าที่ปิดใช้งาน)"]] : []);

  function addLine(line = {}) {
    const fixedText = line.productId == null && line.description; // free-text line kept as-is when editing
    const product = fixedText ? h("div", { class: "small" }, line.description, h("span", { class: "sub muted" }, line.unit))
      : select({ value: line.productId ?? products[0].id, "aria-label": "สินค้า" }, productOptions(line.productId));
    const qty = input({ type: "number", min: "0.0001", step: "any", value: line.quantity ?? 1, required: true, "aria-label": "จำนวน" });
    const price = input({ type: "number", min: "0", step: "0.01", value: line.unitPrice ?? "", placeholder: "ตามสินค้า", "aria-label": "ราคาต่อหน่วย" });
    const row = h("div", { class: "line-row" }, product, qty, price,
      h("button", { type: "button", class: "btn btn-ghost btn-sm", "aria-label": "ลบรายการ", onclick: () => row.remove() }, "✕"));
    row.toLine = () => ({
      productId: fixedText ? null : product.value,
      description: fixedText ? line.description : null,
      unit: fixedText ? line.unit : null,
      quantity: Number(qty.value),
      unitPrice: price.value === "" ? null : Number(price.value),
      discount: line.discount ?? 0,
    });
    lines.append(row);
  }

  (existing?.lines.length ? existing.lines : [{}]).forEach(addLine);
  const customer = select({ name: "customer", value: existing?.customer.id ?? "", required: true }, activeCustomers.map((c) => [c.id, c.name]));
  const vat = select({ value: existing?.vatMode ?? "Exclusive" }, [["Exclusive", "ราคายังไม่รวม VAT (บวก 7%)"], ["Inclusive", "ราคารวม VAT แล้ว"]]);
  const wht = select({ value: existing?.withholdingTaxRate ?? 0 }, [[0, "ไม่หัก"], [1, "1%"], [1.5, "1.5%"], [2, "2%"], [3, "3% (ค่าบริการ)"], [5, "5% (ค่าเช่า)"]]);
  const due = input({ type: "date", value: existing?.dueDate ?? new Date(Date.now() + 30 * 86400000).toISOString().slice(0, 10) });
  const notes = h("textarea", { class: "input", rows: 2, placeholder: "แสดงบนเอกสาร (ไม่บังคับ)" }, existing?.notes ?? "");

  await openForm({
    title: existing ? "แก้ไขใบร่าง" : "สร้างใบแจ้งหนี้ (ใบร่าง)",
    submitText: existing ? "บันทึกการแก้ไข" : "บันทึกใบร่าง",
    body: [
      field("ลูกค้า", customer),
      h("div", { class: "grid-2" }, field("การคิด VAT", vat), field("ภาษีหัก ณ ที่จ่าย", wht)),
      h("div", { class: "grid-2" }, field("วันครบกำหนดชำระ", due), h("div")),
      h("div", { class: "field" }, "รายการ",
        h("div", { class: "line-row line-head" }, h("span", {}, "สินค้า/บริการ"), h("span", {}, "จำนวน"), h("span", {}, "ราคา/หน่วย"), h("span")),
        lines,
        h("div", {}, h("button", { type: "button", class: "btn btn-sm", onclick: () => addLine() }, "+ เพิ่มรายการ"))),
      field("หมายเหตุ", notes),
    ],
    submit: async () => {
      const payload = {
        customerId: customer.value, vatMode: vat.value, withholdingTaxRate: Number(wht.value),
        dueDate: due.value || null, notes: notes.value || null,
        lines: [...lines.children].map((r) => r.toLine()),
      };
      const saved = existing
        ? await api(`invoices/${existing.id}`, { method: "PUT", body: payload })
        : await api("invoices", { method: "POST", body: payload });
      toast(existing ? "บันทึกการแก้ไขแล้ว" : `สร้างใบร่างยอด ${baht(saved.total)} แล้ว`);
      go(`#/invoices/${saved.id}`);
    },
  });
}

async function paymentForm(inv) {
  // One key for this dialog: if the network fails and the user presses save again, the API
  // returns the first payment instead of recording it twice.
  const key = crypto.randomUUID();
  const amount = input({ type: "number", min: "0.01", step: "0.01", max: inv.balance, value: inv.balance.toFixed(2), required: true });
  const date = input({ type: "date", value: todayIso(), max: todayIso(), required: true });
  const method = select({}, Object.entries(METHOD));
  const reference = input({ type: "text", placeholder: "เช่น เลขอ้างอิงการโอน", maxlength: 100 });
  await openForm({
    title: `รับชำระเงิน · ${inv.documentNumber}`,
    submitText: "บันทึกรับชำระ",
    body: [
      h("div", { class: "banner banner-info" }, `ยอดคงค้าง ${baht(inv.balance)}`),
      h("div", { class: "grid-2" }, field("จำนวนเงิน", amount), field("วันที่รับเงิน", date)),
      h("div", { class: "grid-2" }, field("วิธีชำระ", method), field("เลขอ้างอิง", reference)),
    ],
    submit: async () => {
      const p = await api(`invoices/${inv.id}/payments`, {
        method: "POST", headers: { "Idempotency-Key": key },
        body: { amount: Number(amount.value), paidOn: date.value, method: method.value, reference: reference.value || null },
      });
      toast(`ออกใบเสร็จ ${p.receiptNumber} แล้ว`);
      route();
    },
  });
}

async function voidForm(inv) {
  const needsApproval = appSettings.approvals.enabled;
  const reason = h("textarea", { class: "input", rows: 3, required: true, maxlength: 500, placeholder: "เช่น ออกใบผิดลูกค้า" });
  await openForm({
    title: needsApproval ? `ขออนุมัติยกเลิก ${inv.documentNumber}` : `ยกเลิกใบแจ้งหนี้ ${inv.documentNumber}`,
    submitText: needsApproval ? "ส่งคำขออนุมัติ" : "ยืนยันการยกเลิก", danger: !needsApproval,
    body: [
      needsApproval ? h("div", { class: "banner banner-info" }, "การยกเลิกต้องได้รับอนุมัติจากผู้ดูแลระบบหรือฝ่ายบัญชีอีกคน (ไม่ใช่ผู้ขอ) ใบจะถูกยกเลิกเมื่ออนุมัติ") : null,
      h("p", { class: "muted" }, "เลขที่เอกสารจะยังคงอยู่และแสดงเป็น \"ยกเลิก\" ในรายงานภาษีขาย"),
      field("เหตุผล", reason),
    ],
    submit: async () => {
      if (needsApproval) {
        await api("approvals", { method: "POST", body: { kind: "VoidInvoice", invoiceId: inv.id, reason: reason.value } });
        toast("ส่งคำขออนุมัติยกเลิกแล้ว");
        refreshPendingCount();
      } else {
        await api(`invoices/${inv.id}/void`, { method: "POST", body: { reason: reason.value } });
        toast(`ยกเลิก ${inv.documentNumber} แล้ว`);
      }
      route();
    },
  });
}

async function creditForm(inv) {
  const remaining = inv.total - inv.creditedAmount;
  const amount = input({ type: "number", min: "0.01", step: "0.01", max: remaining, required: true, placeholder: money(remaining) });
  const reason = h("textarea", { class: "input", rows: 2, required: true, maxlength: 500, placeholder: "เช่น รับคืนสินค้า, ลดราคาตามที่ตกลง" });
  await openForm({
    title: `ออกใบลดหนี้ · ${inv.documentNumber}`, submitText: "ออกใบลดหนี้",
    body: [
      h("div", { class: "banner banner-info" }, `ลดหนี้ได้สูงสุด ${baht(remaining)} (รวม VAT) ระบบจะแยก VAT ให้อัตโนมัติ`,
        appSettings.approvals.enabled ? ` · ยอดเกิน ${baht(appSettings.approvals.creditNoteLimit)} ต้องขออนุมัติ` : ""),
      field("จำนวนเงินที่ลด (รวม VAT)", amount), field("เหตุผล", reason),
    ],
    submit: async () => {
      const value = Number(amount.value);
      if (appSettings.approvals.enabled && value > appSettings.approvals.creditNoteLimit) {
        await api("approvals", { method: "POST", body: { kind: "CreditNote", invoiceId: inv.id, amount: value, reason: reason.value } });
        toast("ยอดเกินวงเงิน ส่งคำขออนุมัติใบลดหนี้แล้ว");
        refreshPendingCount();
      } else {
        const n = await api(`invoices/${inv.id}/credit-notes`, { method: "POST", body: { amount: value, reason: reason.value } });
        toast(`ออกใบลดหนี้ ${n.documentNumber} แล้ว`);
      }
      route();
    },
  });
}

// ---------------------------------------------------------------- customers

async function viewCustomers() {
  setCrumbs(["ลูกค้า"]);
  const holder = h("div");
  const search = input({ type: "search", placeholder: "ค้นหาชื่อหรือเลขผู้เสียภาษี", "aria-label": "ค้นหา" });
  let page = 1;

  async function load() {
    const q = new URLSearchParams({ page, pageSize: PAGE_SIZE });
    if (search.value.trim()) q.set("search", search.value.trim());
    const data = await api(`customers?${q}`);
    holder.replaceChildren(table([
      { title: "ชื่อลูกค้า", cell: (c) => [h("strong", {}, c.name), c.address ? h("span", { class: "sub" }, c.address) : null] },
      { title: "เลขประจำตัวผู้เสียภาษี", cell: (c) => [taxIdFmt(c.taxId), h("span", { class: "sub" }, branchFmt(c.branchCode))] },
      { title: "ติดต่อ", cell: (c) => [c.email ?? "—", c.phone ? h("span", { class: "sub" }, c.phone) : null] },
      { title: "สถานะ", cell: (c) => pill(c.isActive ? "Active" : "Inactive", c.isActive ? "ใช้งาน" : "ปิดใช้งาน") },
    ], data.items, { onRow: (c) => go(`#/customers/${c.id}`), empty: "ไม่พบลูกค้า" }), pager(data, (p) => { page = p; load(); }));
  }

  let timer;
  search.addEventListener("input", () => { clearTimeout(timer); timer = setTimeout(() => { page = 1; load(); }, 250); });
  await load();
  return h("div", {},
    pageHead("ลูกค้า", "ข้อมูลผู้ซื้อที่พิมพ์บนใบกำกับภาษี",
      can.manageCustomers() ? h("button", { type: "button", class: "btn btn-primary", onclick: () => customerForm() }, "+ เพิ่มลูกค้า") : null),
    card(null, null, h("div", { class: "toolbar" }, search), holder));
}

async function viewCustomer(id) {
  const [c, st] = await Promise.all([api(`customers/${id}`), api(`customers/${id}/statement`)]);
  setCrumbs(["ลูกค้า", "#/customers"], [c.name]);

  const actions = [];
  if (can.manageCustomers()) {
    actions.push(
      h("button", { type: "button", class: "btn", onclick: () => toggleActive("customers", c) }, c.isActive ? "ปิดใช้งาน" : "เปิดใช้งาน"),
      h("button", { type: "button", class: "btn", onclick: () => customerForm(c) }, "แก้ไขข้อมูล"));
  }

  return h("div", {},
    pageHead([c.name, " ", pill(c.isActive ? "Active" : "Inactive", c.isActive ? "ใช้งาน" : "ปิดใช้งาน")],
      `เลขประจำตัวผู้เสียภาษี ${taxIdFmt(c.taxId)} · ${branchFmt(c.branchCode)}`, actions),
    h("div", { class: "kpis" },
      h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, "ยอดคงค้าง"), h("div", { class: "kpi-value" }, baht(st.closingBalance)), h("div", { class: "kpi-foot" }, `ณ วันที่ ${fmtDate(st.asOf)}`)),
      h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, "ที่อยู่"), h("div", { class: "kpi-foot" }, c.address ?? "—")),
      h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, "อีเมล"), h("div", { class: "kpi-foot" }, c.email ?? "—")),
      h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, "โทรศัพท์"), h("div", { class: "kpi-foot" }, c.phone ?? "—"))),
    card("รายการเดินบัญชีลูกหนี้ (Statement)", h("span", { class: "small muted" }, "ใบแจ้งหนี้ · รับชำระ · ใบลดหนี้"), table([
      { title: "วันที่", nowrap: true, cell: (l) => fmtDate(l.date) },
      { title: "เอกสาร", cell: (l) => [h("span", { class: "doc-no" }, l.documentNumber), l.reference ? h("span", { class: "sub" }, `อ้างอิง ${l.reference}`) : null] },
      { title: "รายการ", cell: (l) => l.description },
      { title: "เดบิต", num: true, cell: (l) => (l.debit ? money(l.debit) : "") },
      { title: "เครดิต", num: true, cell: (l) => (l.credit ? money(l.credit) : "") },
      { title: "คงเหลือ", num: true, cell: (l) => money(l.balance) },
    ], st.lines, { empty: "ยังไม่มีเอกสารที่ออกให้ลูกค้ารายนี้" })));
}

async function customerForm(existing) {
  const f = {
    name: input({ value: existing?.name ?? "", required: true, maxlength: 200 }),
    taxId: input({ value: existing?.taxId ?? "", required: true, inputmode: "numeric", maxlength: 13, pattern: "\\d{13}", placeholder: "13 หลัก" }),
    branch: input({ value: existing?.branchCode ?? "00000", inputmode: "numeric", maxlength: 5, pattern: "\\d{5}" }),
    address: h("textarea", { class: "input", rows: 2, maxlength: 500 }, existing?.address ?? ""),
    email: input({ type: "email", value: existing?.email ?? "", maxlength: 254 }),
    phone: input({ value: existing?.phone ?? "", maxlength: 30 }),
  };
  await openForm({
    title: existing ? "แก้ไขข้อมูลลูกค้า" : "เพิ่มลูกค้า",
    body: [
      field("ชื่อลูกค้า / บริษัท", f.name),
      h("div", { class: "grid-2" }, field("เลขประจำตัวผู้เสียภาษี", f.taxId, "ตรวจสอบหลักสุดท้ายอัตโนมัติ"), field("รหัสสาขา", f.branch, "00000 = สำนักงานใหญ่")),
      field("ที่อยู่", f.address),
      h("div", { class: "grid-2" }, field("อีเมล", f.email), field("โทรศัพท์", f.phone)),
    ],
    submit: async () => {
      const body = { name: f.name.value, taxId: f.taxId.value, branchCode: f.branch.value || null, address: f.address.value || null, email: f.email.value || null, phone: f.phone.value || null };
      const saved = existing ? await api(`customers/${existing.id}`, { method: "PUT", body }) : await api("customers", { method: "POST", body });
      toast(existing ? "บันทึกข้อมูลลูกค้าแล้ว" : `เพิ่มลูกค้า ${saved.name} แล้ว`);
      go(`#/customers/${saved.id}`);
    },
  });
}

async function toggleActive(kind, item) {
  try {
    await api(`${kind}/${item.id}/${item.isActive ? "deactivate" : "activate"}`, { method: "POST" });
    toast(item.isActive ? "ปิดใช้งานแล้ว ใช้กับใบร่างใหม่ไม่ได้ แต่เอกสารเดิมไม่เปลี่ยน" : "เปิดใช้งานแล้ว");
    route();
  } catch (e) { toast(e.message, "error"); }
}

// ---------------------------------------------------------------- products

async function viewProducts() {
  setCrumbs(["สินค้าและบริการ"]);
  const data = await api("products?pageSize=100");
  const columns = [
    { title: "รหัสสินค้า", cell: (p) => h("span", { class: "doc-no" }, p.sku) },
    { title: "ชื่อ", cell: (p) => p.name },
    { title: "หน่วย", cell: (p) => p.unit },
    { title: "ราคาต่อหน่วย (ก่อน VAT)", num: true, cell: (p) => money(p.unitPrice) },
    { title: "สถานะ", cell: (p) => pill(p.isActive ? "Active" : "Inactive", p.isActive ? "ใช้งาน" : "ปิดใช้งาน") },
  ];
  if (can.manageProducts()) {
    columns.push({ title: "", cell: (p) => h("div", { class: "actions" },
      h("button", { type: "button", class: "btn btn-sm", onclick: (e) => { e.stopPropagation(); productForm(p); } }, "แก้ไข"),
      h("button", { type: "button", class: "btn btn-sm btn-ghost", onclick: (e) => { e.stopPropagation(); toggleActive("products", p); } }, p.isActive ? "ปิดใช้งาน" : "เปิดใช้งาน")) });
  }
  return h("div", {},
    pageHead("สินค้าและบริการ", can.manageProducts() ? "ราคาจะถูกคัดลอกลงใบแจ้งหนี้ตอนสร้างใบร่าง" : "เพิ่มหรือแก้ไขสินค้าได้เฉพาะผู้ดูแลระบบ",
      can.manageProducts() ? h("button", { type: "button", class: "btn btn-primary", onclick: () => productForm() }, "+ เพิ่มสินค้า") : null),
    card(null, null, table(columns, data.items, { empty: "ยังไม่มีสินค้า" })));
}

async function productForm(existing) {
  const f = {
    sku: input({ value: existing?.sku ?? "", required: true, maxlength: 50, placeholder: "เช่น SVC-001" }),
    name: input({ value: existing?.name ?? "", required: true, maxlength: 200 }),
    unit: input({ value: existing?.unit ?? "", required: true, maxlength: 30, placeholder: "ชิ้น, ชั่วโมง, เดือน" }),
    price: input({ type: "number", min: "0", step: "0.01", value: existing?.unitPrice ?? "", required: true }),
  };
  await openForm({
    title: existing ? "แก้ไขสินค้า" : "เพิ่มสินค้า",
    body: [h("div", { class: "grid-2" }, field("รหัสสินค้า (SKU)", f.sku), field("หน่วย", f.unit)), field("ชื่อสินค้า/บริการ", f.name), field("ราคาต่อหน่วย (ก่อน VAT)", f.price)],
    submit: async () => {
      const body = { sku: f.sku.value, name: f.name.value, unit: f.unit.value, unitPrice: Number(f.price.value) };
      if (existing) await api(`products/${existing.id}`, { method: "PUT", body }); else await api("products", { method: "POST", body });
      toast("บันทึกสินค้าแล้ว");
      route();
    },
  });
}

// ---------------------------------------------------------------- reports

let reportPeriod = null;

async function viewSalesTax() {
  setCrumbs(["รายงาน"], ["รายงานภาษีขาย"]);
  const now = new Date(Date.now() + 7 * 3600 * 1000);
  const periods = Array.from({ length: 12 }, (_, i) => {
    const d = new Date(now.getUTCFullYear(), now.getUTCMonth() - i, 1);
    return `${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, "0")}`;
  });
  reportPeriod ??= periods[0];
  const r = await api(`reports/sales-tax?period=${reportPeriod}`);
  const picker = select({ value: reportPeriod, "aria-label": "เดือนภาษี" }, periods.map((p) => [p, fmtPeriod(p)]));
  picker.style.maxWidth = "220px";
  picker.addEventListener("change", () => { reportPeriod = picker.value; route(); });

  const TYPE = { Invoice: "ใบกำกับภาษี", CreditNote: "ใบลดหนี้" };
  return h("div", {},
    pageHead("รายงานภาษีขาย", `เดือนภาษี ${fmtPeriod(r.period)} · ใช้ประกอบการยื่น ภ.พ.30`,
      h("button", { type: "button", class: "btn", onclick: () => download(`reports/sales-tax?period=${r.period}&format=csv`, `sales-tax-${r.period}.csv`).catch((e) => toast(e.message, "error")) }, "ส่งออก CSV (Excel)")),
    h("div", { class: "kpis" },
      h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, "มูลค่าสินค้า/บริการ"), h("div", { class: "kpi-value" }, baht(r.totalVatableAmount)), h("div", { class: "kpi-foot" }, `${r.rows.length} เอกสาร`)),
      h("div", { class: "card kpi" }, h("div", { class: "kpi-label" }, "ภาษีขาย"), h("div", { class: "kpi-value" }, baht(r.totalVatAmount)), h("div", { class: "kpi-foot" }, "หักใบลดหนี้แล้ว"))),
    card(null, null, h("div", { class: "toolbar" }, h("span", { class: "muted small" }, "เดือนภาษี"), picker), table([
      { title: "วันที่", nowrap: true, cell: (x) => fmtDate(x.date) },
      { title: "เลขที่", cell: (x) => [h("span", { class: "doc-no" }, x.documentNumber), x.reference ? h("span", { class: "sub" }, `อ้างอิง ${x.reference}`) : null] },
      { title: "ประเภท", cell: (x) => [TYPE[x.documentType] ?? x.documentType, x.void ? [" ", pill("Void")] : null] },
      { title: "ผู้ซื้อ", cell: (x) => [x.customerName, h("span", { class: "sub" }, `${taxIdFmt(x.customerTaxId)} · ${branchFmt(x.customerBranchCode)}`)] },
      { title: "มูลค่า", num: true, cell: (x) => money(x.vatableAmount) },
      { title: "ภาษีขาย", num: true, cell: (x) => money(x.vatAmount) },
    ], r.rows, { empty: "ไม่มีเอกสารในเดือนนี้" })));
}

// ---------------------------------------------------------------- approvals

let approvalFilter = "Pending";

async function viewApprovals() {
  setCrumbs(["การอนุมัติ"]);
  const holder = h("div");
  const tabs = [["Pending", "รออนุมัติ"], ["Approved", "อนุมัติแล้ว"], ["Rejected", "ไม่อนุมัติ"], ["", "ทั้งหมด"]];

  async function load() {
    const q = new URLSearchParams({ pageSize: 50 });
    if (approvalFilter) q.set("status", approvalFilter);
    const page = await api(`approvals?${q}`);
    holder.replaceChildren(table([
      { title: "เรื่อง", cell: (a) => [h("strong", {}, APPROVAL_KIND[a.kind]), h("span", { class: "sub" }, h("a", { href: `#/invoices/${a.invoiceId}` }, a.invoiceNumber))] },
      { title: "จำนวน", num: true, cell: (a) => (a.amount ? money(a.amount) : "—") },
      { title: "เหตุผล", cell: (a) => a.reason },
      { title: "ผู้ขอ", cell: (a) => [who(a.requestedByName), h("span", { class: "sub" }, fmtDateTime(a.requestedAt))] },
      { title: "สถานะ", cell: (a) => [approvalPill(a.status),
        a.decidedByName ? h("span", { class: "sub" }, `${who(a.decidedByName)} · ${fmtDateTime(a.decidedAt)}${a.decisionNote ? ` · ${a.decisionNote === "Invoice was voided." ? "ใบแจ้งหนี้ถูกยกเลิกแล้ว" : a.decisionNote}` : ""}${a.resultReference ? ` · ${a.resultReference}` : ""}`) : null] },
      { title: "", cell: (a) => (a.status === "Pending" && can.accounting() ? approvalActions(a) : null) },
    ], page.items, { empty: approvalFilter === "Pending" ? "ไม่มีรายการรออนุมัติ" : "ไม่พบรายการ" }));
  }

  const tabBar = h("div", { class: "tabs", role: "tablist" }, tabs.map(([value, text]) => h("button", {
    type: "button", class: "tab", role: "tab", "aria-selected": String(approvalFilter === value),
    onclick: (e) => {
      approvalFilter = value;
      tabBar.querySelectorAll(".tab").forEach((t) => t.setAttribute("aria-selected", String(t === e.currentTarget)));
      load();
    },
  }, text)));

  await load();
  return h("div", {},
    pageHead("การอนุมัติ", "การยกเลิกใบแจ้งหนี้และใบลดหนี้ที่เกินวงเงินต้องได้รับอนุมัติจากอีกคนหนึ่ง (ผู้ขออนุมัติเองไม่ได้)"),
    card(null, null, h("div", { class: "toolbar" }, tabBar), holder));
}

function approvalActions(a) {
  const own = a.requestedById === session.user.id;
  return h("div", { class: "actions" },
    h("button", {
      type: "button", class: "btn btn-sm btn-primary", disabled: own ? true : null,
      title: own ? "ผู้ขออนุมัติไม่สามารถอนุมัติคำขอของตัวเองได้" : null,
      onclick: () => decide(a, true),
    }, "อนุมัติ"),
    h("button", { type: "button", class: "btn btn-sm", onclick: () => decide(a, false, own) }, own ? "ถอนคำขอ" : "ไม่อนุมัติ"),
    own ? h("span", { class: "small muted" }, "คำขอของคุณ") : null);
}

async function decide(a, approve, withdraw = false) {
  const note = h("textarea", { class: "input", rows: 2, maxlength: 500, required: !approve, placeholder: approve ? "หมายเหตุ (ไม่บังคับ)" : withdraw ? "เหตุผลที่ถอนคำขอ" : "เหตุผลที่ไม่อนุมัติ" });
  await openForm({
    title: `${approve ? "อนุมัติ" : withdraw ? "ถอนคำขอ" : "ไม่อนุมัติ"}: ${APPROVAL_KIND[a.kind]} ${a.invoiceNumber}`,
    submitText: approve ? "อนุมัติและดำเนินการ" : withdraw ? "ยืนยันถอนคำขอ" : "ยืนยันไม่อนุมัติ", danger: !approve,
    body: [
      h("dl", { class: "meta" },
        h("dt", {}, "ใบแจ้งหนี้"), h("dd", {}, a.invoiceNumber),
        a.amount ? [h("dt", {}, "จำนวนเงิน"), h("dd", {}, baht(a.amount))] : null,
        h("dt", {}, "เหตุผลของผู้ขอ"), h("dd", {}, a.reason),
        h("dt", {}, "ผู้ขอ"), h("dd", {}, who(a.requestedByName))),
      approve ? h("div", { class: "banner banner-info" }, a.kind === "VoidInvoice" ? "เมื่ออนุมัติ ใบแจ้งหนี้จะถูกยกเลิกทันที" : "เมื่ออนุมัติ ระบบจะออกใบลดหนี้ทันที") : null,
      field(approve ? "หมายเหตุ" : "เหตุผล", note),
    ],
    submit: async () => {
      const result = await api(`approvals/${a.id}/${approve ? "approve" : "reject"}`, { method: "POST", body: { note: note.value || null } });
      toast(approve ? `อนุมัติแล้ว${result.resultReference ? ` · ออก ${result.resultReference}` : ""}` : withdraw ? "ถอนคำขอแล้ว" : "บันทึกการไม่อนุมัติแล้ว");
      refreshPendingCount();
      route();
    },
  });
}

// ---------------------------------------------------------------- settings

async function viewSettings() {
  setCrumbs(["ระบบ"], ["ตั้งค่าบริษัท"]);
  const s = await api("settings");
  const c = s.company;
  const f = {
    name: input({ value: c.name, required: true, maxlength: 200 }),
    taxId: input({ value: c.taxId, required: true, inputmode: "numeric", maxlength: 13, pattern: "\\d{13}" }),
    branch: input({ value: c.branchCode, required: true, inputmode: "numeric", maxlength: 5, pattern: "\\d{5}" }),
    address: h("textarea", { class: "input", rows: 2, required: true, maxlength: 500 }, c.address),
    phone: input({ value: c.phone ?? "", maxlength: 30 }),
    footer: input({ value: c.footerNote ?? "", maxlength: 300 }),
  };
  const error = h("p", { class: "form-error", role: "alert" });
  const save = h("button", { type: "submit", class: "btn btn-primary" }, "บันทึก");
  const form = h("form", { class: "card-body", style: "display:grid;gap:14px" },
    field("ชื่อบริษัท (ผู้ขาย)", f.name),
    h("div", { class: "grid-2" }, field("เลขประจำตัวผู้เสียภาษี", f.taxId), field("รหัสสาขา", f.branch, "00000 = สำนักงานใหญ่")),
    field("ที่อยู่", f.address),
    h("div", { class: "grid-2" }, field("โทรศัพท์", f.phone), field("ข้อความท้ายเอกสาร", f.footer)),
    error, h("div", {}, save));
  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    save.disabled = true;
    error.textContent = "";
    try {
      const saved = await api("settings/company", {
        method: "PUT",
        body: { name: f.name.value, taxId: f.taxId.value, branchCode: f.branch.value, address: f.address.value, phone: f.phone.value || null, footerNote: f.footer.value || null },
      });
      appSettings.company = saved;
      document.getElementById("org-name").textContent = saved.name;
      toast("บันทึกข้อมูลบริษัทแล้ว เอกสารที่พิมพ์ใหม่จะใช้ข้อมูลนี้");
    } catch (err) { error.textContent = err.message; } finally { save.disabled = false; }
  });

  const a = s.approvals;
  return h("div", {},
    pageHead("ตั้งค่าบริษัท", "ข้อมูลผู้ขายที่พิมพ์บนใบแจ้งหนี้ / ใบกำกับภาษี"),
    h("div", { class: "dash-grid" },
      card("ข้อมูลบริษัท", null, form),
      card("นโยบายการอนุมัติ", null, h("div", { class: "card-body", style: "display:grid;gap:10px" },
        h("div", { class: "kv" }, h("span", { class: "muted" }, "การอนุมัติสองชั้น"), h("strong", {}, a.enabled ? "เปิดใช้งาน" : "ปิด")),
        h("div", { class: "kv" }, h("span", { class: "muted" }, "ยกเลิกใบแจ้งหนี้"), h("span", {}, a.enabled ? "ต้องอนุมัติทุกครั้ง" : "ไม่ต้องอนุมัติ")),
        h("div", { class: "kv" }, h("span", { class: "muted" }, "ใบลดหนี้"), h("span", {}, a.enabled ? `เกิน ${baht(a.creditNoteLimit)} ต้องอนุมัติ` : "ไม่ต้องอนุมัติ")),
        h("p", { class: "small muted" }, "กำหนดผ่านการตั้งค่าระบบ (Approvals__Enabled, Approvals__CreditNoteLimit)")))));
}

// ---------------------------------------------------------------- users

async function viewUsers() {
  setCrumbs(["ระบบ"], ["ผู้ใช้งาน"]);
  const users = await api("auth/users");
  return h("div", {},
    pageHead("ผู้ใช้งาน", "บทบาทกำหนดว่าผู้ใช้เห็นและทำอะไรได้บ้าง"),
    card(null, null, table([
      { title: "ชื่อ", cell: (u) => [h("strong", {}, u.displayName), h("span", { class: "sub" }, u.email)] },
      { title: "บทบาท", cell: (u) => pill("Role", ROLE[u.role] ?? u.role) },
      { title: "เข้าใช้ล่าสุด", cell: (u) => fmtDateTime(u.lastSignInAt) },
    ], users)),
    h("p", { class: "small muted", style: "margin-top:12px" }, "รหัสผ่านของบัญชีตัวอย่างทั้งหมดคือ Demo@1234"));
}

// ---------------------------------------------------------------- sign-in

function signOut(message = "") {
  session = null;
  sessionStorage.removeItem("mi-session");
  document.getElementById("app").hidden = true;
  document.getElementById("login").hidden = false;
  document.getElementById("login-error").textContent = message;
}

function startApp() {
  document.getElementById("login").hidden = true;
  document.getElementById("app").hidden = false;
  const name = session.user.displayName;
  document.getElementById("user-name").textContent = name;
  document.getElementById("user-role").textContent = ROLE[session.user.role] ?? session.user.role;
  document.getElementById("avatar").textContent = name.trim().charAt(0);
  api("settings").then((s) => {
    appSettings = s;
    document.getElementById("org-name").textContent = s.company.name;
  }).catch(() => {});
  refreshPendingCount();
  if (!location.hash || location.hash === "#") location.hash = "#/dashboard"; else route();
}

async function signIn(path, body) {
  const error = document.getElementById("login-error");
  error.textContent = "";
  try {
    session = await api(path, { method: "POST", body });
    sessionStorage.setItem("mi-session", JSON.stringify(session));
    startApp();
  } catch (e) {
    error.textContent = e.message;
  }
}

document.querySelectorAll("#role-buttons [data-role]").forEach((b) =>
  b.addEventListener("click", () => signIn("auth/demo-login", { role: b.dataset.role })));
document.getElementById("login-form").addEventListener("submit", (e) => {
  e.preventDefault();
  signIn("auth/login", { email: document.getElementById("login-email").value, password: document.getElementById("login-password").value });
});
document.getElementById("logout-btn").addEventListener("click", () => signOut());
/** Small screens: the sidebar is a drawer. It closes with ✕, a tap outside, Esc, or choosing any menu item. */
function setNavOpen(open) {
  const app = document.getElementById("app");
  const toggle = document.getElementById("menu-toggle");
  const wasOpen = app.classList.contains("nav-open");
  app.classList.toggle("nav-open", open);
  toggle.setAttribute("aria-expanded", String(open));
  document.body.classList.toggle("no-scroll", open);
  if (open && !wasOpen) document.getElementById("nav-close").focus();
  if (!open && wasOpen && document.activeElement?.closest(".sidebar")) toggle.focus();
}
document.getElementById("menu-toggle").addEventListener("click", () => setNavOpen(!document.getElementById("app").classList.contains("nav-open")));
document.getElementById("nav-close").addEventListener("click", () => setNavOpen(false));
document.getElementById("nav-scrim").addEventListener("click", () => setNavOpen(false));
document.getElementById("nav").addEventListener("click", (e) => { if (e.target.closest("a")) setNavOpen(false); });
document.addEventListener("keydown", (e) => {
  if (e.key === "Escape" && document.getElementById("app").classList.contains("nav-open") && !document.querySelector("dialog[open]")) setNavOpen(false);
});
window.addEventListener("hashchange", route);

if (session && new Date(session.expiresAt) > new Date()) startApp();
else signOut();
