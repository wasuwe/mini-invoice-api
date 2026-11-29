// Mini Invoice demo UI. Plain JS talking to the same-origin API.
// All API data is inserted with textContent (never innerHTML): names come from the public.
"use strict";

const api = "api/v1";
const money = new Intl.NumberFormat("th-TH", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const thaiDate = new Intl.DateTimeFormat("th-TH", { day: "numeric", month: "short", year: "numeric" });
const statusText = { Draft: "ร่าง", Issued: "ออกแล้ว", Paid: "ชำระแล้ว", Void: "ยกเลิก" };
const methodText = { Cash: "เงินสด", BankTransfer: "โอนเงิน", Cheque: "เช็ค", CreditCard: "บัตรเครดิต" };
const actionText = {
  DraftCreated: "สร้างใบร่าง", DraftUpdated: "แก้ไขใบร่าง", DraftDeleted: "ลบใบร่าง",
  Issued: "ออกใบแจ้งหนี้", Voided: "ยกเลิกใบแจ้งหนี้", PaymentRecorded: "รับชำระเงิน",
};

let selectedId = null;
let products = [];

// ---------- session ----------
// The access token lives in sessionStorage: it ends with the tab and is never sent to other sites.
const roleText = { Admin: "ผู้ดูแลระบบ", Accountant: "ฝ่ายบัญชี", Sales: "ฝ่ายขาย", Auditor: "ผู้ตรวจสอบ" };
const can = {
  editDrafts: (r) => ["Admin", "Accountant", "Sales"].includes(r),
  accounting: (r) => ["Admin", "Accountant"].includes(r),
};
let session = JSON.parse(sessionStorage.getItem("mi-session") || "null");
const role = () => session?.user?.role;

// ---------- helpers ----------

function el(tag, props = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(props)) {
    if (key === "class") node.className = value;
    else if (key.startsWith("on")) node.addEventListener(key.slice(2), value);
    else if (value !== undefined && value !== null && value !== false) node.setAttribute(key, value === true ? "" : value);
  }
  for (const child of children.flat()) {
    if (child === null || child === undefined || child === false) continue;
    node.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return node;
}

async function request(path, options = {}) {
  const response = await fetch(`${api}/${path}`, {
    ...options,
    headers: {
      "Content-Type": "application/json",
      ...(session ? { Authorization: `Bearer ${session.accessToken}` } : {}),
      ...(options.headers || {}),
    },
  });
  if (response.status === 401 && !path.startsWith("auth/")) {
    showLogin("เซสชันหมดอายุ กรุณาเข้าสู่ระบบอีกครั้ง");
    throw new Error("ต้องเข้าสู่ระบบ");
  }
  if (response.status === 403) {
    throw new Error(`บทบาท${roleText[role()] ?? ""}ไม่มีสิทธิ์ทำรายการนี้`);
  }
  const body = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) {
    const fieldErrors = body?.errors ? Object.values(body.errors).flat().join(" ") : "";
    throw new Error(fieldErrors || body?.detail || body?.title || `HTTP ${response.status}`);
  }
  return body;
}

const fmtDate = (value) => (value ? thaiDate.format(new Date(value)) : "-");
const chip = (status) => el("span", { class: `chip ${status}` }, statusText[status] ?? status);
const todayThai = () => new Date(Date.now() + 7 * 3600 * 1000).toISOString().slice(0, 10);

// ---------- list ----------

async function loadList() {
  const search = document.getElementById("search").value.trim();
  const page = await request(`invoices?pageSize=100${search ? `&search=${encodeURIComponent(search)}` : ""}`);
  const list = document.getElementById("invoice-list");
  list.replaceChildren(...page.items.map((inv) => el("li", {},
    el("button", {
      type: "button",
      "aria-current": inv.id === selectedId ? "true" : "false",
      onclick: () => select(inv.id),
    },
      el("span", { class: "who" }, inv.customerName),
      el("span", { class: "amount" }, money.format(inv.total)),
      el("span", { class: "meta" }, chip(inv.status), " ", inv.documentNumber ?? "ยังไม่ออกเลข"),
      el("span", { class: "meta" }, inv.balance > 0 && inv.status === "Issued" ? `ค้าง ${money.format(inv.balance)}` : ""),
    ))));
  document.getElementById("list-empty").hidden = page.items.length > 0;
}

// ---------- detail ----------

async function select(id) {
  selectedId = id;
  const [invoice, audit, payments] = await Promise.all([
    request(`invoices/${id}`),
    request(`invoices/${id}/audit`),
    request(`invoices/${id}/payments`),
  ]);
  renderDetail(invoice, audit.items, payments.items);
  await loadList();
}

function renderDetail(inv, audit, payments) {
  const message = el("p", { class: "error", role: "alert" });
  const busy = async (button, work) => {
    button.disabled = true;
    message.className = "error";
    message.textContent = "";
    try { await work(); } catch (e) { message.textContent = e.message; } finally { button.disabled = false; }
  };

  const toolbar = el("div", { class: "toolbar" },
    el("button", { type: "button", onclick: () => openPdf(inv.id) }, "📄 PDF"));

  if (inv.status === "Draft" && can.accounting(role())) {
    const issue = el("button", { type: "button", class: "primary" }, "ออกใบแจ้งหนี้");
    issue.addEventListener("click", () => busy(issue, async () => {
      await request(`invoices/${inv.id}/issue`, { method: "POST" });
      await select(inv.id);
    }));
    const remove = el("button", { type: "button", class: "danger" }, "ลบใบร่าง");
    remove.addEventListener("click", () => busy(remove, async () => {
      await request(`invoices/${inv.id}`, { method: "DELETE" });
      selectedId = null;
      document.getElementById("detail").replaceChildren(el("p", { class: "placeholder" }, "ลบใบร่างแล้ว"));
      await loadList();
    }));
    toolbar.append(issue, remove);
  } else if (inv.status === "Draft" && can.editDrafts(role())) {
    toolbar.append(el("span", { class: "meta" }, "ฝ่ายบัญชีเป็นผู้ออกใบแจ้งหนี้"));
  }

  const sections = [];

  if (inv.status === "Issued" && can.accounting(role())) {
    const amount = el("input", { type: "number", min: "0.01", step: "0.01", value: inv.balance.toFixed(2), "aria-label": "จำนวนเงิน" });
    const method = el("select", { "aria-label": "วิธีชำระ" },
      Object.entries(methodText).map(([value, text]) => el("option", { value }, text)));
    const pay = el("button", { type: "button", class: "primary" }, "บันทึกรับชำระ");
    pay.addEventListener("click", () => busy(pay, async () => {
      // One key per click: a network retry of this same request cannot record the payment twice.
      await request(`invoices/${inv.id}/payments`, {
        method: "POST",
        headers: { "Idempotency-Key": crypto.randomUUID() },
        body: JSON.stringify({ amount: Number(amount.value), paidOn: todayThai(), method: method.value }),
      });
      await select(inv.id);
    }));
    sections.push(el("div", { class: "box" }, el("h3", {}, "รับชำระเงิน"),
      el("div", { class: "row" }, amount, method), el("p", {}, pay)));

    if (inv.amountPaid === 0) {
      const reason = el("input", { type: "text", placeholder: "เหตุผลที่ยกเลิก", "aria-label": "เหตุผลที่ยกเลิก" });
      const voidBtn = el("button", { type: "button", class: "danger" }, "ยกเลิกใบแจ้งหนี้");
      voidBtn.addEventListener("click", () => busy(voidBtn, async () => {
        await request(`invoices/${inv.id}/void`, { method: "POST", body: JSON.stringify({ reason: reason.value }) });
        await select(inv.id);
      }));
      sections.push(el("div", { class: "box" }, el("h3", {}, "ยกเลิก (void)"), reason, el("p", {}, voidBtn)));
    }
  }

  const totals = el("div", { class: "totals" },
    "รวมเป็นเงิน", money.format(inv.subtotal),
    inv.vatMode === "Inclusive" ? ["มูลค่าก่อน VAT", money.format(inv.vatableAmount)] : [],
    `VAT ${inv.vatRate}%`, money.format(inv.vatAmount),
    el("span", { class: "strong" }, "รวมทั้งสิ้น"), el("span", { class: "strong" }, money.format(inv.total)),
    inv.withholdingTaxAmount > 0
      ? [`หัก ณ ที่จ่าย ${inv.withholdingTaxRate}%`, `-${money.format(inv.withholdingTaxAmount)}`,
         el("span", { class: "strong" }, "ยอดชำระสุทธิ"), el("span", { class: "strong" }, money.format(inv.amountDue))]
      : [],
    inv.amountPaid > 0 ? ["ชำระแล้ว", money.format(inv.amountPaid), "คงค้าง", money.format(inv.balance)] : []);

  // Native replaceChildren would print arrays and null as text, so flatten and drop empties first.
  const parts = [
    el("div", { class: "detail-head" },
      el("div", {},
        el("h2", {}, inv.documentNumber ?? "ใบร่าง", " ", chip(inv.status)),
        el("p", { class: "customer" }, inv.customer.name, " · เลขผู้เสียภาษี ", inv.customer.taxId),
        el("p", { class: "customer" }, "วันที่ออก ", fmtDate(inv.issueDate), " · ครบกำหนด ", fmtDate(inv.dueDate))),
      toolbar),
    message,
    el("table", {},
      el("thead", {}, el("tr", {},
        el("th", {}, "#"), el("th", {}, "รายการ"), el("th", { class: "num" }, "จำนวน"),
        el("th", { class: "num" }, "ราคา/หน่วย"), el("th", { class: "num" }, "ส่วนลด"), el("th", { class: "num" }, "จำนวนเงิน"))),
      el("tbody", {}, inv.lines.map((l) => el("tr", {},
        el("td", {}, l.lineNumber), el("td", {}, l.description),
        el("td", { class: "num" }, `${l.quantity} ${l.unit}`), el("td", { class: "num" }, money.format(l.unitPrice)),
        el("td", { class: "num" }, l.discount ? money.format(l.discount) : "-"), el("td", { class: "num" }, money.format(l.amount)))))),
    totals,
    inv.voidReason ? el("p", { class: "error" }, "ยกเลิกเพราะ: ", inv.voidReason) : null,
    sections,
    payments.length ? el("div", { class: "box" }, el("h3", {}, "การชำระเงิน"),
      el("ul", { class: "audit" }, payments.map((p) =>
        el("li", {}, el("time", {}, fmtDate(p.paidOn)), `${p.receiptNumber} · ${methodText[p.method] ?? p.method} · ${money.format(p.amount)}`)))) : null,
    el("div", { class: "box" }, el("h3", {}, "ประวัติ (audit log)"),
      el("ul", { class: "audit" }, audit.map((a) =>
        el("li", {}, el("time", {}, new Date(a.at).toLocaleTimeString("th-TH")), actionText[a.action] ?? a.action, el("span", { class: "meta" }, ` · ${a.actor}`))))),
  ];
  document.getElementById("detail").replaceChildren(...parts.flat().filter(Boolean));
}

async function openPdf(id) {
  // The PDF endpoint needs the bearer token, so fetch it and show the bytes in a new tab.
  const response = await fetch(`${api}/invoices/${id}/pdf`, { headers: { Authorization: `Bearer ${session.accessToken}` } });
  if (!response.ok) return;
  const url = URL.createObjectURL(await response.blob());
  window.open(url, "_blank", "noopener");
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

// ---------- new draft ----------

function addLine() {
  const line = document.getElementById("line-template").content.firstElementChild.cloneNode(true);
  line.querySelector(".line-product").replaceChildren(...products.map((p) =>
    el("option", { value: p.id }, `${p.name} · ${money.format(p.unitPrice)}/${p.unit}`)));
  line.querySelector(".line-remove").addEventListener("click", () => line.remove());
  document.getElementById("draft-lines").append(line);
}

async function openDraftDialog() {
  const [customers, productPage] = await Promise.all([
    request("customers?pageSize=100"),
    request("products?pageSize=100"),
  ]);
  products = productPage.items.filter((p) => p.isActive);
  document.getElementById("draft-customer").replaceChildren(...customers.items.filter((c) => c.isActive)
    .map((c) => el("option", { value: c.id }, c.name)));
  document.getElementById("draft-lines").replaceChildren();
  document.getElementById("draft-error").textContent = "";
  addLine();
  document.getElementById("draft-dialog").showModal();
}

async function submitDraft(event) {
  event.preventDefault();
  const submit = document.getElementById("draft-submit");
  submit.disabled = true;
  try {
    const lines = [...document.querySelectorAll("#draft-lines .line")].map((line) => ({
      productId: line.querySelector(".line-product").value,
      quantity: Number(line.querySelector(".line-qty").value),
    }));
    const draft = await request("invoices", {
      method: "POST",
      body: JSON.stringify({
        customerId: document.getElementById("draft-customer").value,
        vatMode: document.getElementById("draft-vat").value,
        withholdingTaxRate: Number(document.getElementById("draft-wht").value),
        lines,
      }),
    });
    document.getElementById("draft-dialog").close();
    await select(draft.id);
  } catch (e) {
    document.getElementById("draft-error").textContent = e.message;
  } finally {
    submit.disabled = false;
  }
}

// ---------- wiring ----------

let searchTimer;
document.getElementById("search").addEventListener("input", () => {
  clearTimeout(searchTimer);
  searchTimer = setTimeout(loadList, 250);
});
document.getElementById("new-draft-btn").addEventListener("click", openDraftDialog);
document.getElementById("add-line").addEventListener("click", addLine);
document.getElementById("draft-form").addEventListener("submit", submitDraft);
document.getElementById("draft-cancel").addEventListener("click", () => document.getElementById("draft-dialog").close());

function showLogin(message = "") {
  session = null;
  sessionStorage.removeItem("mi-session");
  document.getElementById("app").hidden = true;
  document.getElementById("login").hidden = false;
  document.getElementById("user-chip").hidden = true;
  document.getElementById("logout-btn").hidden = true;
  document.getElementById("login-error").textContent = message;
}

function startApp() {
  document.getElementById("login").hidden = true;
  document.getElementById("app").hidden = false;
  const chip = document.getElementById("user-chip");
  chip.replaceChildren(el("strong", {}, session.user.displayName), ` · ${roleText[session.user.role] ?? session.user.role}`);
  chip.hidden = false;
  document.getElementById("logout-btn").hidden = false;
  document.getElementById("new-draft-btn").hidden = !can.editDrafts(role());
  document.getElementById("detail").replaceChildren(el("p", { class: "placeholder" }, "เลือกใบแจ้งหนี้ทางซ้ายเพื่อดูรายละเอียด"));
  loadList().catch((e) => {
    document.getElementById("list-empty").hidden = false;
    document.getElementById("list-empty").textContent = `โหลดข้อมูลไม่ได้: ${e.message}`;
  });
}

async function signIn(path, body) {
  const error = document.getElementById("login-error");
  error.textContent = "";
  try {
    session = await request(path, { method: "POST", body: JSON.stringify(body) });
    sessionStorage.setItem("mi-session", JSON.stringify(session));
    startApp();
  } catch (e) {
    error.textContent = e.message;
  }
}

document.querySelectorAll("#role-buttons button").forEach((button) =>
  button.addEventListener("click", () => signIn("auth/demo-login", { role: button.dataset.role })));
document.getElementById("login-form").addEventListener("submit", (event) => {
  event.preventDefault();
  signIn("auth/login", {
    email: document.getElementById("login-email").value,
    password: document.getElementById("login-password").value,
  });
});
document.getElementById("logout-btn").addEventListener("click", () => showLogin());

if (session && new Date(session.expiresAt) > new Date()) startApp();
else showLogin();
