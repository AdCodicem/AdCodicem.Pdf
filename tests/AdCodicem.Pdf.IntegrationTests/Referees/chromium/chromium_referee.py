"""Says what Chromium makes of pages, for the tests that compare the HTML engine with it (ChromiumReferee.cs).

select <questions.json>   the questions are [{"html": ..., "selectors": [...]}]; the answer, on standard output, is for each page
                          and each selector the places among all the elements of those querySelectorAll() returns, or null where it refuses it

Nothing is fetched: every request is aborted, and the scripts of a page do not run.
"""

import json
import sys

from playwright.sync_api import sync_playwright

SELECT = """selectors => {
    const places = new Map([...document.querySelectorAll('*')].map((element, place) => [element, place]));
    return selectors.map(selector => {
        try {
            return [...document.querySelectorAll(selector)].map(element => places.get(element));
        } catch {
            return null;
        }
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


def main():
    command, path = sys.argv[1:]
    actions = {"select": select}

    with open(path, encoding="utf-8") as file:
        questions = json.load(file)

    with sync_playwright() as playwright:
        browser = playwright.chromium.launch()
        json.dump(actions[command](browser, questions), sys.stdout)
        browser.close()


if __name__ == "__main__":
    main()
