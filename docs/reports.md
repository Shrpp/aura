# Problem reports

**Settings → Data and version → Report a problem** sends what the person writes, and the details of Aura shown below it, to the maintainer by email. It needs no account.

Aura sends the text to a small script in the maintainer's Google account, [`scripts/reports/Code.gs`](../scripts/reports/Code.gs), and the script writes the email. This way Aura holds no password and no email address.

## Setting it up

Only the maintainer does this, once:

1. Signed in to the Google account that receives the reports, open [script.new](https://script.new). Replace what is there with `Code.gs` and save.
2. Press **Deploy → New deployment**, choose the type **Web app**, **Execute as: Me** and **Who has access: Anyone**.
3. Authorize it. It only asks to send email as you and to see your address.
4. Copy the address that ends in `/exec` to `Address` in `src/Aura/Infrastructure/ProblemReport.cs`.

To change the script later, use **Deploy → Manage deployments → Edit → New version**. A new deployment would have another address, and the installed copies would keep the earlier one.

## Limits

The address is public, like all of Aura, so anyone could send text to it. The script accepts at most 6000 characters each time and 40 reports a day, and sends them as plain text. To stop it, archive the deployment. Without an address, Aura only offers to copy the report.
