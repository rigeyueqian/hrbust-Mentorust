use std::{
    io::{self, Write},
    ptr,
};
use windows_sys::Win32::{Foundation::ERROR_NOT_FOUND, Security::Credentials::*};
type Result<T> = std::result::Result<T, Box<dyn std::error::Error>>;
const TARGET: &str = "Mentorust/HRBUST/Wired";
fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(Some(0)).collect()
}
fn save(key: &str, user: &str, pass: &str) -> Result<()> {
    if user.is_empty()
        || pass.is_empty()
        || user.contains('\0')
        || pass.contains('\0')
        || user.len() > 128
        || pass.len() > 256
    {
        return Err("账号或密码为空、过长或含有无效字符".into());
    }
    let mut target = wide(key);
    let mut name = wide(user);
    let mut secret: Vec<u16> = pass.encode_utf16().collect();
    let mut c: CREDENTIALW = unsafe { std::mem::zeroed() };
    c.Type = CRED_TYPE_GENERIC;
    c.TargetName = target.as_mut_ptr();
    c.UserName = name.as_mut_ptr();
    c.Persist = CRED_PERSIST_LOCAL_MACHINE;
    c.CredentialBlob = secret.as_mut_ptr().cast();
    c.CredentialBlobSize = (secret.len() * 2) as u32;
    if unsafe { CredWriteW(&c, 0) } == 0 {
        return Err(io::Error::last_os_error().into());
    }
    Ok(())
}
fn read(key: &str) -> Result<Option<(String, String)>> {
    let mut raw = ptr::null_mut();
    if unsafe { CredReadW(wide(key).as_ptr(), CRED_TYPE_GENERIC, 0, &mut raw) } == 0 {
        let err = io::Error::last_os_error();
        if err.raw_os_error() == Some(ERROR_NOT_FOUND as i32) {
            return Ok(None);
        }
        return Err(err.into());
    }
    struct Guard(*mut CREDENTIALW);
    impl Drop for Guard {
        fn drop(&mut self) {
            unsafe { CredFree(self.0.cast()) }
        }
    }
    let _guard = Guard(raw);
    let c = unsafe { &*raw };
    if c.UserName.is_null() || c.CredentialBlob.is_null() || c.CredentialBlobSize % 2 != 0 {
        return Err("凭据损坏，请重新设置".into());
    }
    let mut len = 0;
    unsafe {
        while *c.UserName.add(len) != 0 {
            len += 1
        }
    }
    let user = String::from_utf16(unsafe { std::slice::from_raw_parts(c.UserName, len) })?;
    let bytes =
        unsafe { std::slice::from_raw_parts(c.CredentialBlob, c.CredentialBlobSize as usize) };
    let pass = String::from_utf16(
        &bytes
            .chunks_exact(2)
            .map(|b| u16::from_le_bytes([b[0], b[1]]))
            .collect::<Vec<_>>(),
    )?;
    Ok(Some((user, pass)))
}
fn forget(key: &str) -> Result<()> {
    if unsafe { CredDeleteW(wide(key).as_ptr(), CRED_TYPE_GENERIC, 0) } == 0 {
        let err = io::Error::last_os_error();
        if err.raw_os_error() != Some(ERROR_NOT_FOUND as i32) {
            return Err(err.into());
        }
    }
    Ok(())
}
fn prompt(s: &str) -> Result<String> {
    print!("{}", s);
    io::stdout().flush()?;
    let mut v = String::new();
    if io::stdin().read_line(&mut v)? == 0 {
        return Err("输入已取消".into());
    }
    Ok(v.trim().to_owned())
}
fn setup() -> Result<()> {
    let user = prompt("校园网账号（留空取消）> ")?;
    if user.is_empty() {
        return Ok(());
    }
    let pass = rpassword::prompt_password("密码（输入时不显示）> ")?;
    if pass != rpassword::prompt_password("确认密码 > ")? {
        return Err("两次密码不一致，未更改".into());
    }
    save(TARGET, &user, &pass)?;
    println!("已保存到当前用户的 Windows 凭据管理器。");
    Ok(())
}
fn wired() -> Result<String> {
    let dev = pcap::Device::list()?
        .into_iter()
        .find(|d| {
            d.desc
                .as_deref()
                .unwrap_or("")
                .contains("Realtek PCIe GbE Family Controller")
        })
        .ok_or("找不到 Realtek 有线网卡，请检查 Npcap 和网卡状态")?;
    if crate::net::get_network_interface_by_name(&dev.name).is_none() {
        return Err("无法匹配有线网卡".into());
    }
    Ok(dev.name)
}
fn connect() -> Result<()> {
    let nic = wired()?;
    if read(TARGET)?.is_none() {
        setup()?
    }
    if let Some((user, pass)) = read(TARGET)? {
        println!("请保持窗口开启，按 Ctrl+C 停止。");
        crate::auth(nic, user, pass, 1);
    }
    Ok(())
}
pub fn run() -> Result<()> {
    match std::env::args().nth(1).as_deref() {
        Some("network-check") => {
            let nic=wired()?;
            let mac=crate::net::get_network_interface_by_name(&nic).and_then(|x|x.mac).ok_or("missing adapter")?;
            let n=crate::net::parameters(&mac.octets()).ok_or("missing network")?;
            println!("DHCP={} IP={} mask={} gateway={} DNS={}",n.dhcp,n.ip!=[0;4],n.mask!=[0;4],n.gateway!=[0;4],!n.dns.is_empty());
            return Ok(());
        }
        Some("check") => {
            wired()?;
            println!("Realtek 有线网卡匹配成功，未发送认证请求。");
            return Ok(());
        }
        Some("connect") => return connect(),
        Some("setup") => return setup(),
        Some("self-test") => {
            let key = format!(
                "Mentorust/Test/{}-{:?}",
                std::process::id(),
                std::time::SystemTime::now()
                    .duration_since(std::time::UNIX_EPOCH)?
                    .as_nanos()
            );
            if read(&key)?.is_some() {
                return Err("测试键冲突".into());
            }
            save(&key, "测试 user", "a 密码&%")?;
            let first = read(&key);
            forget(&key)?;
            if first? != Some(("测试 user".into(), "a 密码&%".into())) || read(&key)?.is_some()
            {
                return Err("验证失败".into());
            }
            println!("临时凭据保存、读取和删除验证成功。");
            return Ok(());
        }
        Some(_) => return Err("支持 setup / connect / check / self-test".into()),
        None => {}
    }
    loop {
        println!("\nMentorust  |  哈理工有线校园网  |  Realtek\n1 连接（请先退出锐捷）\n2 保存或更新账号密码\n3 删除已保存的账号密码\n0 退出");
        let result = match prompt("请选择 > ")?.as_str() {
            "1" => connect(),
            "2" => setup(),
            "3" if prompt("确认删除本程序保存的凭据？输入 YES > ")? == "YES" => {
                forget(TARGET).map(|_| println!("已清除。"))
            }
            "0" => return Ok(()),
            _ => continue,
        };
        if let Err(e) = result {
            eprintln!("操作失败：{e}")
        }
    }
}
