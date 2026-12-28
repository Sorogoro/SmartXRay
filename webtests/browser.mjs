import {chromium} from 'playwright-core';
import {join} from 'node:path';
import {strict as assert} from 'node:assert';
import {setTimeout as delay} from 'node:timers/promises';

export async function verifyWeb({base,home,item,info,pw}) {
    const browser=await chromium.launch({
        executablePath:process.env.SXR_BROWSER_PATH, headless:true,
        args:['--disable-background-networking','--disable-sync','--autoplay-policy=no-user-gesture-required']
    });
    try {
        const page=await browser.newPage({viewport:{width:1380,height:850},locale:'de-DE',serviceWorkers:'block'});
        page.setDefaultTimeout(15000);
        await page.route('**/*',r=>r.request().url().startsWith(base+'/') ? r.continue() : r.abort());
        await page.goto(base+'/web/index.html');
        await page.waitForSelector('.btnManual:visible, #txtManualName:visible');
        await delay(550);
        if(await page.locator('.btnManual').isVisible()) await page.click('.btnManual',{timeout:1000}).catch(()=>{});
        await page.fill('#txtManualName','TestAdmin');
        await page.fill('#txtManualPassword',pw);
        await page.click('.manualLoginForm button[type=submit]');
        await page.waitForSelector('#loginPage:not(.hide)',{state:'hidden'});
        await delay(650);
        await page.goto(base+'/web/index.html#/configurationpage?name=SmartXRay');
        await page.waitForSelector('#sxr-overview:visible');
        await page.waitForSelector('#sxr-settings button[type=submit]:enabled');
        await page.screenshot({path:join(home,'admin.png')});
        const saved=page.waitForResponse(r=>r.url().includes('/SmartXRay/Admin') && r.request().method()==='POST');
        await page.click('#sxr-settings button[type=submit]');
        assert.equal((await saved).status(),204);
        await page.locator('#sxr-admin summary').last().click();
        await page.fill('#sxr-search input','SXR Fixture');
        await page.click('#sxr-search button');
        await page.waitForSelector('#sxr-tools:visible');
        await page.waitForSelector('#sxr-voice-fields:enabled');
        await page.goto(base+'/web/index.html#/details?id='+item.Id+'&serverId='+info.Id);
        await page.click('.btnPlay:visible');
        await page.waitForSelector('.videoPlayerContainer video');
        await page.waitForSelector('.sxr-toggle',{state:'attached'});
        await delay(600);
        await page.screenshot({path:join(home,'video-before-hover.png')});
        await page.mouse.move(10,10);
        await page.mouse.move(350,550,{steps:4});
        // Moving over the player must open the panel without a click and without moving focus into it.
        await page.waitForSelector('#sxr-panel:not([hidden])');
        assert.equal(await page.getAttribute('.sxr-toggle','aria-expanded'),'true');
        assert.equal(await page.evaluate(()=>document.querySelector('#sxr-panel').contains(document.activeElement)),false);
        await page.click('.sxr-toggle:visible');
        assert.equal(await page.getAttribute('.sxr-toggle','aria-expanded'),'true');
        await page.waitForSelector('#sxr-panel li');
        for (const [t,text,shot] of [[2,'Lea Winter','player'],[8,'Allgemeine Besetzung','gap']]) {
            await page.evaluate(seconds=>{
                const video=document.querySelector('.videoPlayerContainer video');
                video.pause();
                video.currentTime=seconds;
            },t);
            await page.waitForFunction(label=>document.querySelector('#sxr-panel')?.innerText.includes(label),text);
            if(t===2) assert.match(await page.innerText('#sxr-panel'),/In dieser Szene/);
            await page.screenshot({path:join(home,shot+'.png')});
        }
        console.log('Jellyfin Web admin, search, player, language and gap OK');
    } finally { await browser.close(); }
}
