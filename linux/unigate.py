import json
import math
import os
import re
import time
import tkinter as tk
from concurrent.futures import ThreadPoolExecutor
from http.cookiejar import CookieJar
from tkinter import ttk
from urllib.parse import urlencode
from urllib.request import HTTPCookieProcessor, HTTPRedirectHandler, build_opener, Request
from xml.etree import ElementTree

APP_VERSION = "2.0.0"
MIT_LICENSE = """MIT License

Copyright (c) 2026 Karo

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE."""

GATEWAY = "https://gate1.urmia.ac.ir:8090/"
PORTAL = "https://gate1.urmia.ac.ir:8450/userportal/"
INDEX = PORTAL + "webpages/myaccount/index.jsp"
STATUS = PORTAL + "webpages/myaccount/AccountStatus.jsp"


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def parse_size(cell):
    if "NAWithDot" in cell or "N.A" in cell:
        return math.inf
    match = re.search(r"\d[\d,.]*", re.sub("<[^>]+>", "", cell))
    if not match:
        raise ValueError("Invalid quota")
    unit = re.search(r"([KMGT])B", cell.upper())
    factor = 1024 ** ("KMGT".index(unit[1]) - 1) if unit else 1
    return float(match[0].replace(",", "")) * factor


def tag(xml, name):
    content = re.sub(r"<\?xml.*?\?>", "", xml)
    return (ElementTree.fromstring(f"<reply>{content}</reply>").findtext(".//" + name) or "").strip()


def remaining(html):
    row = html.split("Language.CycleDownloadedData", 1)[1].split("</tr>")[0]
    cells = re.findall(r"<td\b[^>]*>(.*?)</td>", row, re.S)
    total, left = parse_size(cells[0]), parse_size(cells[4])
    if math.isfinite(total) and math.isinf(left):
        used = parse_size(cells[3])
        if not math.isfinite(used):
            raise ValueError("Missing usage")
        return max(0, total - used)
    return left


class Account:
    def __init__(self, user, password):
        self.user = user
        self.password = password
        self.left = None
        self.http = build_opener(NoRedirect(), HTTPCookieProcessor(CookieJar()))
        self.token = None

    def request(self, url, fields=None, headers=None):
        data = urlencode(fields).encode() if fields else None
        with self.http.open(Request(url, data, headers or {}), timeout=10) as response:
            return response.read(2_000_000).decode("utf-8", "replace")

    def session(self, mode):
        fields = dict(username=self.user, mode=mode, a=int(time.time() * 1000), producttype=0)
        if mode == 192:
            fields["username"] = self.user.lower()
            xml = self.request(GATEWAY + "live?" + urlencode(fields))
            return tag(xml, "ack") == "ack"
        if mode == 191:
            fields["password"] = self.password
        path, expected = ("login.xml", "LIVE") if mode == 191 else ("logout.xml", "LOGIN")
        xml = self.request(GATEWAY + path, fields)
        return tag(xml, "status") == expected

    def refresh(self):
        headers = {"Referer": INDEX, "X-Requested-With": "XMLHttpRequest"}
        stamp = int(time.time() * 1000)
        self.left = None
        try:
            if not self.token:
                payload = dict(username=self.user, password=self.password, languageid="1")
                fields = dict(mode=451, json=json.dumps(payload), __RequestType="ajax", t=stamp)
                result = json.loads(self.request(PORTAL + "Controller", fields, headers))
                if str(result["status"]) != "200":
                    return
                self.token = re.search(r"c\$rFt0k3n\s*=\s*'([^']+)'", self.request(INDEX))[1]
            headers["X-CSRF-Token"] = self.token
            self.left = remaining(self.request(f"{STATUS}?popup=0&t={stamp}", headers=headers))
        except (OSError, ValueError, TypeError, IndexError, KeyError):
            self.token = None


class Session:
    def __init__(self):
        self.accounts = {}
        self.active = None
        self.manual = False

    def disconnect(self):
        previous, self.active = self.active, None
        if previous and not previous.session(193):
            raise ValueError("Logout unconfirmed")
        return "Disconnected"

    def connect(self, account, manual=True):
        if self.active is not account:
            self.disconnect()
            if not account.session(191):
                return "Login rejected"
        self.active = account
        self.manual = manual
        return "Manual selection" if manual else "Smart connect"

    def smart(self):
        for account in self.accounts.values():
            account.refresh()
        eligible = [a for a in self.accounts.values() if a.left is not None and a.left > 450]
        if not eligible:
            return "No eligible account · Check quotas"
        return self.connect(max(eligible, key=lambda a: a.left), False)

    def check(self):
        current = self.active
        if not current:
            return "Disconnected"
        self.active = None
        if not current.session(192):
            return self.connect(current, self.manual)
        self.active = current
        current.refresh()
        if current.left is None:
            return "Quota unavailable"
        if current.left <= 300:
            return "Low quota · Manual" if self.manual else self.smart()
        return "Manual" if self.manual else "Smart connect"


class Window:
    def __init__(self, root):
        self.root = root
        self.session = Session()
        self.pool = ThreadPoolExecutor(1)
        self.busy = False
        root.title(f"UniGate · by Karo")
        root.minsize(620, 440)
        icon_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "assets", "unigate.png")
        if os.path.exists(icon_path):
            try:
                self._icon = tk.PhotoImage(file=icon_path)
                root.iconphoto(True, self._icon)
            except tk.TclError:
                pass
        style = ttk.Style()
        style.theme_use("clam")
        bg, panel, accent = "#0a0d13", "#11151e", "#34d3b8"
        style.configure(".", background=bg, foreground="#e7ebf3", fieldbackground=panel, padding=6)
        style.configure("Treeview", background=panel, rowheight=36)
        style.configure("TButton", background="#151a25", foreground="#e7ebf3", padding=10)
        style.map("TButton", background=[("pressed", "#1f2a3a"), ("active", "#1b2130")])
        style.configure("Primary.TButton", background=accent, foreground="#05201b")
        style.map("Primary.TButton", background=[("pressed", "#28b49d"), ("active", "#52dcc5")])
        root.configure(background=bg, padx=20, pady=20)
        header = ttk.Frame(root)
        header.pack(fill="x")
        self.status = ttk.Label(header, text="Disconnected", font=("Sans", 17), foreground=accent)
        self.status.pack(side="left", anchor="w")
        ttk.Button(header, text="About", command=self.show_about).pack(side="right")
        self.detail = ttk.Label(root, text="UniGate by Karo · Accounts stay in memory until you quit", foreground="#8b95a8")
        self.detail.pack(anchor="w")
        self.progress = ttk.Progressbar(root, mode="indeterminate")
        self.progress.pack(fill="x", pady=8)
        self.rows = ttk.Treeview(root, columns=("user", "quota"), show="headings", height=5, selectmode="browse")
        self.rows.heading("user", text="Account")
        self.rows.heading("quota", text="Remaining")
        self.rows.pack(fill="both", expand=True)
        actions = ttk.Frame(root)
        actions.pack(fill="x")
        self.buttons = []
        for label, fn in [("Smart connect", self.session.smart), ("Connect selected", self.select),
                          ("Disconnect", self.session.disconnect), ("Remove", self.remove)]:
            button = ttk.Button(actions, text=label, command=lambda f=fn: self.run(f))
            button.pack(side="left", padx=3)
            self.buttons.append(button)
        self.buttons[0].configure(style="Primary.TButton")
        form = ttk.Frame(root)
        form.pack(fill="x")
        ttk.Label(form, text="Username").grid(row=0, column=0, sticky="w")
        ttk.Label(form, text="Password").grid(row=0, column=1, sticky="w")
        self.user = ttk.Entry(form)
        self.password = ttk.Entry(form, show="•")
        self.user.grid(row=1, column=0, sticky="ew")
        self.password.grid(row=1, column=1, sticky="ew", padx=8)
        form.columnconfigure((0, 1), weight=1)
        add = ttk.Button(form, text="Add account", command=self.add)
        add.grid(row=1, column=2)
        self.buttons.append(add)
        self.user.focus()
        root.after(30000, self.tick)

    def tick(self):
        if self.session.active and not self.busy:
            self.run(self.session.check)
        self.root.after(30000, self.tick)

    def add(self):
        user, password = self.user.get().strip(), self.password.get()
        if not user or not password or user in self.session.accounts:
            self.detail.configure(text="Enter a new username and password")
            return
        account = Account(user, password)
        self.session.accounts[user] = account
        self.password.delete(0, "end")
        self.user.delete(0, "end")
        self.run(account.refresh)

    def select(self):
        return self.session.connect(self.selected)

    def remove(self):
        if self.selected is self.session.active:
            return "Disconnect first"
        del self.session.accounts[self.selected.user]
        return "Account removed"

    def run(self, fn):
        if self.busy:
            return
        self.selected = self.session.accounts.get(self.rows.focus())
        if fn in (self.select, self.remove) and not self.selected:
            self.detail.configure(text="Select an account first")
            return
        self.busy = True
        for button in self.buttons:
            button.state(["disabled"])
        self.progress.start(14)
        labels = {self.session.smart: "Checking quotas…", self.session.disconnect: "Disconnecting…",
                  self.session.check: "Checking session…", self.select: "Connecting…"}
        self.detail.configure(text=labels.get(fn, "Updating accounts…"))
        self.finish(self.pool.submit(fn))

    def finish(self, future):
        if not future.done():
            self.root.after(80, self.finish, future)
            return
        self.busy = False
        self.progress.stop()
        for button in self.buttons:
            button.state(["!disabled"])
        try:
            message = future.result()
        except TimeoutError:
            message = "Gateway timed out"
        except (OSError, ElementTree.ParseError, ValueError):
            message = "Session unconfirmed · Check campus Wi-Fi and retry"
        active = self.session.active
        self.status.configure(text=f"Connected · {active.user}" if active else "Disconnected")
        self.detail.configure(text=message or "Account added")
        if self.rows.get_children():
            self.rows.delete(*self.rows.get_children())
        for user, account in self.session.accounts.items():
            left = account.left
            quota = "Unavailable" if left is None else "Unlimited" if math.isinf(left) else f"{left:,.0f} MB"
            self.rows.insert("", "end", iid=user, values=(user, quota))
        if self.selected and self.rows.exists(self.selected.user):
            self.rows.focus(self.selected.user)
            self.rows.selection_set(self.selected.user)

    def show_about(self):
        bg, panel, accent, muted = "#0a0d13", "#11151e", "#34d3b8", "#8b95a8"
        win = tk.Toplevel(self.root)
        win.title("About UniGate")
        win.configure(background=bg, padx=20, pady=20)
        win.geometry("480x440")
        win.transient(self.root)
        win.grab_set()
        ttk.Label(win, text="UniGate", font=("Sans", 18, "bold"), foreground="#e7ebf3").pack(anchor="w")
        ttk.Label(win, text=f"v{APP_VERSION} · Crafted by Karo", font=("Sans", 10), foreground=accent).pack(anchor="w", pady=(0, 8))
        ttk.Label(win, text="Campus Wi-Fi & quota manager for Urmia University.", foreground=muted).pack(anchor="w", pady=(0, 4))
        ttk.Label(win, text="GitHub: https://github.com/Its-Karo/UniGate", foreground=accent).pack(anchor="w", pady=(0, 12))
        box = tk.Text(win, wrap="word", height=14, bg=panel, fg="#aeb6c6", relief="flat", padx=12, pady=10, font=("Monospace", 9))
        box.insert("1.0", MIT_LICENSE + "\n\nThird-Party: Python Standard Library & Tkinter (PSF License).")
        box.configure(state="disabled")
        box.pack(fill="both", expand=True)
        ttk.Button(win, text="Close", style="Primary.TButton", command=win.destroy).pack(anchor="e", pady=(12, 0))


if __name__ == "__main__":
    window = tk.Tk()
    Window(window)
    window.mainloop()
