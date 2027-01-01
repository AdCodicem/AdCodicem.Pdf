"""Says what Chromium makes of pages, for the tests that compare the HTML engine with it (ChromiumReferee.cs).

select <questions.json>   the questions are [{"html": ..., "selectors": [...]}]; the answer, on standard output, is for each page
                          and each selector the places among all the elements of those querySelectorAll() returns, or null where it refuses it;
                          "a { b" is the selector b of a rule nested in a rule for a

compute <questions.json>  the questions are [{"html": ..., "declarations": [...], "properties": [...]}]; the answer is for each page and
                          each text of declarations, set as the style of the element whose id is "subject", what the properties it
                          changes compute to, or null where it takes none of the declarations

Nothing is fetched: every request is aborted, and the scripts of a page do not run.
"""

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


def main():
    command, path = sys.argv[1:]
    actions = {"select": select, "compute": compute}

    with open(path, encoding="utf-8") as file:
        questions = json.load(file)

    with sync_playwright() as playwright:
        browser = playwright.chromium.launch()
        json.dump(actions[command](browser, questions), sys.stdout)
        browser.close()


if __name__ == "__main__":
    main()
