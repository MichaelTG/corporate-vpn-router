# SPDX-License-Identifier: GPL-3.0-or-later
"""Router for Windows as a person uses it, on a real Windows desktop.

Runs the installer wizard, then drives the installed Router.exe with the real mouse
pointer and keyboard (pywinauto click_input and send_keys go through SendInput, as a
hand on the mouse does). After every step the whole screen is saved as a picture and
the visible texts of Router's windows are written next to it.

  python user_walkthrough.py SETUP.exe OUT_DIR

The gateway cannot be reached from CI. The first sign-in runs the real engine to show
what a person sees then; the next ones put fake_gateway_engine.py in place of
Engine\\session.py, which asks the same questions as the gateway.
Exit code 1 lists the problems found in OUT_DIR\\problems.txt.
"""
import json
import os
import shutil
import subprocess
import sys
import time
import traceback
from pathlib import Path

from PIL import ImageGrab
from pywinauto import Desktop, mouse
from pywinauto.keyboard import send_keys

sys.stdout.reconfigure(encoding='utf-8')
sys.stderr.reconfigure(encoding='utf-8')
SETUP = Path(sys.argv[1]).resolve()
OUT = Path(sys.argv[2]).resolve()
OUT.mkdir(parents=True, exist_ok=True)
APP = Path(os.environ['LOCALAPPDATA']) / 'Programs' / 'Corporate VPN Router'
ENGINE = APP / 'Engine'
START_MENU = Path(os.environ['APPDATA']) / 'Microsoft' / 'Windows' / 'Start Menu' / 'Programs' / 'Corporate VPN Router.lnk'
MAIN = 'Corporate VPN Router'
ACCESS = 'Доступы · Corporate VPN Router'
DIAGNOSTICS = 'Диагностика · Corporate VPN Router'
SECRETS = ('123456', 'Pa ss')

problems = []
step_number = 0
desktop = Desktop(backend='uia')


def note(text):
    line = time.strftime('%H:%M:%S ') + text
    print(line, flush=True)
    with open(OUT / 'steps.txt', 'a', encoding='utf-8') as steps:
        steps.write(line + '\n')


def problem(text):
    note('PROBLEM: ' + text)
    problems.append(f'{step_number:02d}: {text}')


def window(title, timeout=20):
    spec = desktop.window(title=title, control_type='Window')
    spec.wait('visible', timeout=timeout)
    return spec


def shown(element):
    try:
        return element.is_visible()
    except Exception:
        return False


def visible_texts(title):
    try:
        spec = desktop.window(title=title, control_type='Window')
        if not spec.exists(timeout=0.5):
            return []
        return [(e.element_info.control_type, e.window_text()) for e in spec.wrapper_object().descendants() if shown(e) and e.window_text()]
    except Exception as error:
        return [('error', repr(error))]


def shot(name):
    global step_number
    step_number += 1
    stem = f'{step_number:02d}-{name}'
    ImageGrab.grab(all_screens=True).save(OUT / (stem + '.png'))
    with open(OUT / (stem + '.txt'), 'w', encoding='utf-8') as texts:
        for title in (MAIN, ACCESS, DIAGNOSTICS):
            items = visible_texts(title)
            if items:
                texts.write(f'== {title}\n')
                texts.writelines(f'{kind}: {text}\n' for kind, text in items)
    note('shot ' + stem)
    for title in (MAIN, ACCESS, DIAGNOSTICS):
        check_inside(title)


def find(title, name, kind='Button', timeout=10):
    spec = window(title).child_window(title=name, control_type=kind)
    spec.wait('visible', timeout=timeout)
    return spec.wrapper_object()


def front(title):
    """Brings the window forward, as a person clicks on it before using it."""
    window(title).wrapper_object().set_focus()
    time.sleep(0.3)


def close_explorer():
    """Explorer windows Router opened to show a file: a person closes them with ×."""
    for top in desktop.windows(class_name='CabinetWClass'):
        rect = top.rectangle()
        top.set_focus()
        mouse.click(coords=(rect.right - 23, rect.top + 15))
        note('closed Explorer: ' + top.window_text())
        time.sleep(1)


def check_inside(title):
    """Every visible text of the window lies inside it: nothing runs past an edge."""
    try:
        spec = desktop.window(title=title, control_type='Window')
        if not spec.exists(timeout=0.3):
            return
        top = spec.wrapper_object()
        frame = top.rectangle()
        dialogs = [w.rectangle() for w in top.children(control_type='Window')]
        for element in top.descendants():
            box0 = element.rectangle()
            if any(d.left <= box0.left and box0.right <= d.right and d.top <= box0.top and box0.bottom <= d.bottom for d in dialogs):
                continue
            if element.element_info.control_type not in ('Text', 'Button', 'RadioButton', 'CheckBox', 'Edit') or not shown(element) or not element.window_text():
                continue
            box = element.rectangle()
            if box.width() <= 0 or box.height() <= 0:
                continue
            if box.left < frame.left or box.right > frame.right + 1 or box.top < frame.top or box.bottom > frame.bottom + 1:
                problem(f'«{element.window_text()[:60]}» runs past the edge of {title}: {box} outside {frame}')
    except Exception as error:
        note('edge check failed ' + repr(error))


def click(title, name, kind='Button', timeout=10):
    front(title)
    element = find(title, name, kind, timeout)
    if not element.is_enabled():
        problem(f'«{name}» is shown but disabled')
    element.click_input()
    note(f'clicked «{name}» in {title}')
    time.sleep(0.8)


def escape(text):
    return ''.join('{' + c + '}' if c in '{}+^%~()' else c for c in text)


def type_text(text):
    send_keys(escape(text), with_spaces=True, pause=0.03)
    note('typed ' + ('*' * len(text) if any(s in text for s in SECRETS) else repr(text)))


def press(keys):
    send_keys(keys)
    note('pressed ' + keys)


def until(condition, what, timeout=30):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            if condition():
                return True
        except Exception:
            pass
        time.sleep(0.4)
    problem('did not see ' + what + f' within {timeout} s')
    return False


def main_texts():
    return [text for _, text in visible_texts(MAIN)]


def has_text(title, fragment):
    return any(fragment in text for _, text in visible_texts(title))


def primary():
    for name in ('Подключить', 'Отменить вход', 'Отключить рабочий туннель', 'Отключение…'):
        if desktop.window(title=MAIN, control_type='Window').child_window(title=name, control_type='Button').exists(timeout=0.2):
            return name
    return None


def check_main(step):
    """What must hold in the main window at any moment."""
    texts = main_texts()
    if not texts:
        problem(f'{step}: the Router window is not on screen')
        return
    for single in ('Код + пароль', 'Ключ доступа в браузере', 'Доступы…', 'Диагностика…'):
        count = texts.count(single)
        if count != 1:
            problem(f'{step}: «{single}» shown {count} times')
    if texts.count('Отменить вход') > 1:
        problem(f'{step}: «Отменить вход» shown twice')
    for secret in SECRETS:
        if any(secret in text for text in texts):
            problem(f'{step}: a typed secret is visible as text')
    try:
        rect = window(MAIN).wrapper_object().rectangle()
        screen = ImageGrab.grab(all_screens=True).size
        if rect.left < 0 or rect.top < 0 or rect.right > screen[0] or rect.bottom > screen[1]:
            problem(f'{step}: the window does not fit on the screen: {rect}')
    except Exception as error:
        problem(f'{step}: {error!r}')


def close(title):
    """The × in the window's corner, clicked with the mouse."""
    target = window(title).wrapper_object()
    target.set_focus()
    rect = target.rectangle()
    mouse.click(coords=(rect.right - 23, rect.top + 15))
    note('clicked × of ' + title)
    time.sleep(1)


def edit_boxes(title, secret=None):
    boxes = [e for e in window(title).wrapper_object().descendants(control_type='Edit') if shown(e)]
    if secret is not None:
        boxes = [e for e in boxes if bool(e.element_info.element.CurrentIsPassword) == secret]
    return boxes


def table_rows():
    """The first column of «Мои доступы» as screen readers see it."""
    rows = []
    try:
        for item in window(ACCESS).wrapper_object().descendants():
            name = item.window_text()
            if name.startswith('Адрес Row ') or name.startswith('Адрес Строка '):
                try:
                    rows.append(item.legacy_properties().get('Value', ''))
                except Exception:
                    rows.append('?')
    except Exception as error:
        note('table read failed ' + repr(error))
    return rows


# --- Steps -----------------------------------------------------------------------------

def install():
    note('running ' + SETUP.name)
    subprocess.Popen([str(SETUP)])
    wizard = desktop.window(title_re='Установка.*Corporate VPN Router.*', control_type='Window')
    wizard.wait('visible', timeout=60)
    for page in range(10):
        time.sleep(1.5)
        shot(f'installer-page-{page + 1}')
        accept = wizard.child_window(title_re='^Я принимаю.*', control_type='RadioButton')
        if accept.exists(timeout=0.5) and not accept.wrapper_object().is_selected():
            accept.wrapper_object().click_input()
            note('accepted the license')
            time.sleep(0.5)
        pressed = None
        for name in ('Установить', 'Далее', 'Завершить'):
            button = wizard.child_window(title_re=f'.*{name}.*', control_type='Button')
            if button.exists(timeout=0.5) and button.wrapper_object().is_enabled():
                button.wrapper_object().click_input()
                note(f'installer: «{name}»')
                pressed = name
                break
        if pressed == 'Завершить':
            break
        if not wizard.exists(timeout=1):
            break
    if not (APP / 'Router.exe').exists():
        problem('Router.exe is not installed')


def first_window():
    window(MAIN, timeout=60)
    time.sleep(2)
    shot('router-first-launch')
    check_main('first launch')
    click(MAIN, 'Подключить')
    time.sleep(1)
    shot('connect-without-rules')
    if not has_text(MAIN, 'Откройте «Доступы…» и добавьте адреса.'):
        problem('connecting without rules says nothing')


def access_by_hand():
    click(MAIN, 'Доступы…')
    window(ACCESS)
    time.sleep(1.5)
    shot('access-opened')
    boxes = edit_boxes(ACCESS)
    if not boxes:
        problem('no field to type addresses in «Доступы»')
        return
    boxes[0].click_input()
    type_text('superset.corp.example')
    press('{ENTER}')
    type_text('https://owa.example/owa/')
    shot('access-addresses-typed')
    click(ACCESS, 'Разобрать')
    until(lambda: any(name.startswith('Добавить ') and name != 'Добавить 0' for _, name in visible_texts(ACCESS)), 'the parsed addresses', 60)
    shot('access-parsed')
    added = [name for _, name in visible_texts(ACCESS) if name.startswith('Добавить ') and name[9:].isdigit()]
    if added:
        click(ACCESS, added[0])
        time.sleep(1)
    shot('access-added-by-hand')
    note('rows after adding by hand: ' + json.dumps(table_rows(), ensure_ascii=False))


def file_dialog():
    """Windows shows the open-file dialog inside the window that asked for it."""
    dialog = window(ACCESS).child_window(title_re='Open|Открытие|Открыть', control_type='Window')
    dialog.wait('visible', timeout=20)
    return dialog


def access_import(rules_file):
    click(ACCESS, 'Импорт…')
    dialog = file_dialog()
    time.sleep(1)
    shot('import-dialog')
    type_text(rules_file.name)
    press('{ENTER}')
    time.sleep(2)
    shot('access-imported')
    rows = table_rows()
    note('rows after import: ' + json.dumps(rows, ensure_ascii=False))
    if not has_text(ACCESS, 'Правил в файле: 16.'):
        problem('import note «Правил в файле: 16.» is not shown')
    if rows and len(rows) != len(set(rows)):
        problem('duplicate rows after import: ' + ', '.join(rows))
    if not has_text(ACCESS, 'без короткого имени: db2.corp.example (db)'):
        problem('the import does not say that «db» cannot be the short name of db2.corp.example')
    if rows and not any('redis.corp.example' in row for row in rows):
        problem('imported rule redis.corp.example is not in the table')
    # The same file again changes nothing.
    click(ACCESS, 'Импорт…')
    file_dialog()
    time.sleep(1)
    type_text(rules_file.name)
    press('{ENTER}')
    time.sleep(2)
    shot('access-imported-twice')
    if rows and table_rows() != rows:
        problem('the second import changed the table')
    if not has_text(ACCESS, 'Все они уже есть в списке.'):
        problem('the second import does not say the rules are already there')


def access_save_and_reopen():
    click(ACCESS, 'Сохранить')
    until(lambda: has_text(ACCESS, 'Список сохранён') or has_text(ACCESS, 'Не сохранено'), 'the save result', 60)
    shot('access-saved')
    if not has_text(ACCESS, 'Список сохранён'):
        problem('«Сохранить» did not save the list')
    rows = table_rows()
    close(ACCESS)
    shot('access-closed')
    click(MAIN, 'Доступы…')
    window(ACCESS)
    time.sleep(1.5)
    shot('access-reopened')
    if rows and table_rows() != rows:
        problem('rows changed after reopening «Доступы»')
    close(ACCESS)


def diagnostics():
    click(MAIN, 'Диагностика…')
    window(DIAGNOSTICS)
    time.sleep(1.5)
    shot('diagnostics-opened')
    try:
        click(DIAGNOSTICS, 'Проверить Check Point…')
        until(lambda: has_text(DIAGNOSTICS, 'Отчёт сохранён') or has_text(DIAGNOSTICS, 'не удалось'), 'the Check Point report', 90)
        shot('diagnostics-check-point')
        close_explorer()
    except Exception as error:
        problem('«Проверить Check Point…»: ' + repr(error))
    try:
        click(DIAGNOSTICS, 'Открыть журнал')
        time.sleep(3)
        shot('diagnostics-log-opened')
        close_explorer()
    except Exception as error:
        problem('«Открыть журнал»: ' + repr(error))
    close(DIAGNOSTICS)


def type_login(login):
    front(MAIN)
    boxes = edit_boxes(MAIN, secret=False)
    if not boxes:
        problem('no login field in the main window')
        return
    boxes[0].click_input()
    press('^a{BACKSPACE}')
    type_text(login)


def real_engine():
    type_login('ivanov')
    shot('login-typed')
    check_main('login typed')
    click(MAIN, 'Подключить')
    started = time.time()
    seen = []
    for at in (2, 6, 15, 30, 60, 100):
        while time.time() - started < at:
            time.sleep(0.3)
        shot(f'real-engine-{at}s')
        check_main(f'real engine {at} s')
        texts = main_texts()
        seen.append(texts)
        if primary() == 'Подключить':
            break
    if primary() != 'Подключить':
        click(MAIN, 'Отменить вход')
        until(lambda: primary() == 'Подключить', '«Подключить» after cancel', 15)
        shot('real-engine-cancelled')
    note('real engine ended with: ' + json.dumps(main_texts()[:8], ensure_ascii=False))


def use_fake_engine(mode):
    real = ENGINE / 'session.real.py'
    if not real.exists():
        shutil.copy2(ENGINE / 'session.py', real)
    shutil.copy2(Path(__file__).with_name('fake_gateway_engine.py'), ENGINE / 'session.py')
    (ENGINE / 'fake-mode.txt').write_text(mode, encoding='utf-8')
    (ENGINE / 'fake-replies.txt').unlink(missing_ok=True)


def silent_gateway():
    use_fake_engine('silent')
    click(MAIN, 'Подключить')
    time.sleep(8)
    shot('silent-gateway-8s')
    time.sleep(20)
    shot('silent-gateway-28s')
    check_main('silent gateway')
    if not has_text(MAIN, 'Шлюз не отвечает'):
        problem('a silent gateway is not shown as «Шлюз не отвечает»')
    click(MAIN, 'Отменить вход')
    until(lambda: primary() == 'Подключить', '«Подключить» after cancelling a silent gateway', 15)
    shot('silent-gateway-cancelled')


def sign_in():
    use_fake_engine('signin')
    type_login('ivanov')
    click(MAIN, 'Подключить')
    until(lambda: has_text(MAIN, 'Шлюз ждёт вашего ответа') and edit_boxes(MAIN, secret=True), 'the code question with a field', 30)
    shot('signin-code-asked')
    check_main('code asked')
    front(MAIN)
    boxes = edit_boxes(MAIN, secret=True)
    if not boxes:
        problem('no hidden-text field for the answer')
    else:
        boxes[0].click_input()
    type_text('123456')
    shot('signin-code-typed')
    check_main('code typed')
    press('{ENTER}')
    until(lambda: has_text(MAIN, 'Рабочий пароль'), 'the password question', 30)
    shot('signin-password-asked')
    check_main('password asked')
    front(MAIN)
    boxes = edit_boxes(MAIN, secret=True)
    if not boxes:
        problem('no hidden-text field for the answer')
    else:
        boxes[0].click_input()
    type_text('Pa ss"1')
    shot('signin-password-typed')
    check_main('password typed')
    click(MAIN, 'Продолжить')
    until(lambda: primary() == 'Отключить рабочий туннель', 'the connected state', 40)
    time.sleep(2)
    shot('signin-connected')
    check_main('connected')
    replies = (ENGINE / 'fake-replies.txt').read_text(encoding='utf-8').splitlines() if (ENGINE / 'fake-replies.txt').exists() else []
    got = [json.loads(line) for line in replies]
    note(f'the gateway got {len(got)} answers')
    if got != ['ivanov', '123456', 'Pa ss"1']:
        problem('the gateway did not get exactly what was typed: ' + json.dumps(['*' if i else v for i, v in enumerate(got)], ensure_ascii=False) + f' ({len(got)} answers)')
    click(MAIN, 'Отключить рабочий туннель')
    until(lambda: primary() == 'Подключить', '«Подключить» after disconnect', 20)
    shot('signin-disconnected')
    check_main('disconnected')


def reopen_and_tray():
    close(MAIN)
    shot('window-closed-router-in-tray')
    os.startfile(str(START_MENU))
    window(MAIN, timeout=20)
    time.sleep(1.5)
    shot('reopened-from-start-menu')
    check_main('reopened')
    try:
        tray = desktop.window(class_name='Shell_TrayWnd')
        icons = [b for b in tray.wrapper_object().descendants(control_type='Button') if 'Router' in b.window_text() or 'Подключ' in b.window_text()]
        if not icons:
            overflow = [b for b in tray.wrapper_object().descendants(control_type='Button') if 'hidden' in b.window_text().lower() or 'скрыт' in b.window_text().lower()]
            if overflow:
                overflow[0].click_input()
                time.sleep(1.5)
                icons = [button for top in desktop.windows() for button in top.descendants(control_type='Button') if 'Router' in button.window_text()]
        if icons:
            note('tray icon: ' + icons[0].window_text())
            icons[0].click_input(button='right')
            time.sleep(1.5)
            shot('tray-menu')
            press('{ESC}')
        else:
            note('tray icon not found by UI Automation; see the pictures')
            shot('taskbar')
    except Exception as error:
        note('tray: ' + repr(error))


def write_rules(path):
    def rule(domain, scope='exact', alias=None, tcp=None):
        item = {'domain': domain, 'scope': scope, 'tcp': tcp or '*'}
        if alias:
            item['alias'] = alias
        return item
    profile = {
        'version': 2,
        'sites': [
            rule('corp.example', 'tree'), rule('owa.example', 'tree'), rule('superset.corp.example'),
            rule('master1.corp.example', alias='master1'), rule('admin.testrwa.example', 'tree'),
            rule('testrwa.example'), rule('log1.corp.example', alias='log1'),
            rule('kafka.corp.example', tcp=[9092]), rule('pg.corp.example', tcp=[5432], alias='pg'),
            rule('git.corp.example', tcp=[22, 443], alias='git'), rule('grafana.corp.example'),
            rule('jira.example'), rule('wiki.example'), rule('k8s.corp.example', tcp=[6443]),
            rule('redis.corp.example', tcp=[6379]), rule('db2.corp.example', alias='db'),
        ],
        'beforeLogin': ['idp.example', 'mypc.example', 'my.example'],
        'ports': [443],
    }
    path.write_text(json.dumps(profile, ensure_ascii=False, indent=2), encoding='utf-8')
    return path


def main():
    # Where a file sent from the Mac lands, with a Cyrillic name as on the user's PC.
    downloads = Path(os.environ['USERPROFILE']) / 'Downloads'
    downloads.mkdir(exist_ok=True)
    rules = write_rules(downloads / 'Router-мой-набор.json')
    steps = [install, first_window, access_by_hand, lambda: access_import(rules), access_save_and_reopen,
             diagnostics, real_engine, silent_gateway, sign_in, reopen_and_tray]
    for step in steps:
        name = getattr(step, '__name__', 'step')
        note('--- ' + name)
        try:
            step()
        except Exception:
            problem(name + ' crashed:\n' + traceback.format_exc())
            try:
                shot('crash-' + name)
            except Exception:
                pass
    events = subprocess.run(
        ['powershell', '-NoProfile', '-Command',
         "Get-WinEvent -FilterHashtable @{LogName='Application'; StartTime=(Get-Date).AddHours(-1)} -ErrorAction SilentlyContinue | "
         "Where-Object { $_.ProviderName -in '.NET Runtime','Application Error','Windows Error Reporting' } | "
         "Format-List TimeCreated,ProviderName,Id,Message | Out-String -Width 400"],
        capture_output=True, text=True, encoding='utf-8', errors='replace')
    (OUT / 'windows-errors.txt').write_text(events.stdout + events.stderr, encoding='utf-8')
    if 'Router' in events.stdout:
        problem('Windows recorded a Router crash, see windows-errors.txt')
    log = Path(os.environ['LOCALAPPDATA']) / 'Corporate VPN Router' / 'router.log'
    if log.exists():
        shutil.copy2(log, OUT / 'router.log')
        for line in log.read_text(encoding='utf-8', errors='replace').splitlines():
            if ' crash: ' in line:
                problem('Router logged a crash: ' + line[:300])
    (OUT / 'problems.txt').write_text('\n'.join(problems) + '\n', encoding='utf-8')
    note(f'{len(problems)} problems')
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
