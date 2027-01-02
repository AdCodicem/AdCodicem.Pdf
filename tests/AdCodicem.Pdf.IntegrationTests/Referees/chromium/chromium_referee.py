"""Says what Chromium makes of pages, for the tests that compare the HTML engine with it (ChromiumReferee.cs).

select <questions.json>   the questions are [{"html": ..., "selectors": [...]}]; the answer, on standard output, is for each page
                          and each selector the places among all the elements of those querySelectorAll() returns, or null where it refuses it;
                          "a { b" is the selector b of a rule nested in a rule for a

compute <questions.json>  the questions are [{"html": ..., "declarations": [...], "properties": [...]}]; the answer is for each page and
                          each text of declarations, set as the style of the element whose id is "subject", what the properties it
                          changes compute to, or null where it takes none of the declarations

cascade <questions.json>  the questions are [{"html": ..., "properties": [...]}]; the answer is for each page {"styles": [...], "elements": [...]}:
                          what each different style computes to when the page is printed, nothing of it being displayed so that lengths
                          are not those of boxes, and for each element the places among them of its own style, of that of its ::before
                          and of that of its ::after, or null where it has none

layout <pages.json>       the pages are texts of HTML; the answer is for each of them the border box, as getBoundingClientRect() gives it
                          on a page of 800 by 1000 CSS pixels under print emulation, of each element in the body that has one and is not in
                          a line, in order: {"name": its id or its tag, "box": [left, top, width, height]}. Lines are 1.25 times as high as
                          the font is large, and end where the text says, where the page does not say otherwise

print <pages.json>        the pages are texts of HTML; the answer is for each of them what Chromium prints of it, in base64, on the paper its own @page rule
                          asks for, once the fonts it holds are read, each letter where its font puts it rather than at a whole pixel

Nothing is fetched: every request is aborted, and the scripts of a page do not run.
"""

import base64
import json
import sys

from playwright.sync_api import sync_playwright

SELECT = """selectors => {
    const places = new Map([...document.querySelectorAll('*')].map((element, place) => [element, place]));
    const sheet = new CSSStyleSheet();
    document.adoptedStyleSheets = [sheet];
    CSS.registerProperty({ name: '--nested', syntax: '*', inherits: false });
    const nested = (outer, inner) => {
        sheet.replaceSync(`${outer} { ${inner} { --nested: 1 } }`);
        return sheet.cssRules[0].cssRules[0] instanceof CSSStyleRule
            ? [...places.keys()].filter(element => getComputedStyle(element).getPropertyValue('--nested')).map(element => places.get(element))
            : null;
    };
    return selectors.map(selector => {
        if (selector.includes(' { ')) {
            return nested(...selector.split(' { '));
        }

        try {
            return [...document.querySelectorAll(selector)].map(element => places.get(element));
        } catch {
            return null;
        }
    });
}"""


COMPUTE = """({declarations, properties}) => {
    const subject = document.getElementById('subject');
    const style = getComputedStyle(subject);
    const initial = new Map(properties.map(name => [name, style.getPropertyValue(name)]).filter(([, value]) => value !== ''));
    return declarations.map(text => {
        subject.style.cssText = text;
        if (subject.style.length === 0) {
            return null;
        }
        return Object.fromEntries([...initial.keys()].map(name => [name, style.getPropertyValue(name)]).filter(([name, value]) => value !== initial.get(name)));
    });
}"""


CASCADE = """properties => {
    document.documentElement.style.setProperty('display', 'none', 'important');
    const styles = [];
    const places = new Map();
    const place = style => {
        const values = properties.map(name => style.getPropertyValue(name));
        const key = JSON.stringify(values);
        if (!places.has(key)) {
            places.set(key, styles.length);
            styles.push(Object.fromEntries(properties.map((name, index) => [name, values[index]]).filter(([, value]) => value !== '')));
        }
        return places.get(key);
    };
    const part = (element, name) => {
        const style = getComputedStyle(element, name);
        return style.content === 'none' || style.content === 'normal' ? null : place(style);
    };
    const elements = [...document.querySelectorAll('*')].map(element =>
        [place(getComputedStyle(element)), part(element, '::before'), part(element, '::after')]);
    return {styles, elements};
}"""


LAYOUT = """() => {
    const style = document.createElement('style');
    style.textContent = 'html { line-height: 1.25; white-space: nowrap }';
    document.head.prepend(style);
    return [...document.body.querySelectorAll('*')]
        .filter(element => !['none', 'contents', 'inline'].includes(getComputedStyle(element).display) && element.getClientRects().length)
        .map(element => {
            const box = element.getBoundingClientRect();
            return { name: element.id || element.localName, box: [box.left + scrollX, box.top + scrollY, box.width, box.height] };
        });
}"""


def select(browser, questions):
    context = browser.new_context(java_script_enabled=False, offline=True)
    context.route("**/*", lambda route: route.abort())
    answers = []

    for question in questions:
        page = context.new_page()
        page.set_content(question["html"])
        answers.append(page.evaluate(SELECT, question["selectors"]))
        page.close()

    return answers


def compute(browser, questions):
    context = browser.new_context(java_script_enabled=False, offline=True, viewport={"width": 800, "height": 1000})
    context.route("**/*", lambda route: route.abort())
    answers = []

    for question in questions:
        page = context.new_page()
        page.set_content(question["html"])
        answers.append(page.evaluate(COMPUTE, question))
        page.close()

    return answers


def cascade(browser, questions):
    context = browser.new_context(java_script_enabled=False, offline=True, viewport={"width": 800, "height": 1000})
    context.route("**/*", lambda route: route.abort())
    answers = []

    for question in questions:
        page = context.new_page()
        page.emulate_media(media="print")
        page.set_content(question["html"])
        answers.append(page.evaluate(CASCADE, question["properties"]))
        page.close()

    return answers


def layout(browser, pages):
    context = browser.new_context(java_script_enabled=False, offline=True, viewport={"width": 800, "height": 1000})
    context.route("**/*", lambda route: route.abort())
    page = context.new_page()
    page.emulate_media(media="print")
    answers = []

    for html in pages:
        page.set_content(html)
        answers.append(page.evaluate(LAYOUT))

    return answers


def print_pages(browser, pages):
    context = browser.new_context(java_script_enabled=False, offline=True)
    context.route("**/*", lambda route: route.abort())
    page = context.new_page()
    answers = []

    for html in pages:
        page.set_content(html)
        page.evaluate("() => document.fonts.ready.then(() => null)")
        answers.append(base64.b64encode(page.pdf(prefer_css_page_size=True, print_background=True)).decode("ascii"))

    return answers


def main():
    command, path = sys.argv[1:]
    actions = {"select": select, "compute": compute, "cascade": cascade, "layout": layout, "print": print_pages}

    with open(path, encoding="utf-8") as file:
        questions = json.load(file)

    with sync_playwright() as playwright:
        # A font hinted for a screen has letters of a whole number of pixels, on paper too.
        browser = playwright.chromium.launch(args=["--font-render-hinting=none"] if command == "print" else [])
        json.dump(actions[command](browser, questions), sys.stdout)
        browser.close()


if __name__ == "__main__":
    main()
